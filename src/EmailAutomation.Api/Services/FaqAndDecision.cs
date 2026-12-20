using EmailAutomation.Configuration;
using System.Text.Json;
using System.Text.RegularExpressions;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Services;

public sealed record FaqMatchResult(bool Accepted, FaqQuestion? Faq, AutomationRule? Rule, decimal Score, decimal Margin, string? FailedStep,
    decimal? Threshold = null, string Method = "Lexical");

public class FaqMatchingService(AppDbContext db, EmbeddingService embeddings, Microsoft.Extensions.Options.IOptions<AutomationOptions> automation)
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "and", "or", "to", "of", "in", "on", "for", "is", "are", "be", "my", "i", "you", "your",
        "can", "could", "would", "do", "does", "it", "with", "at", "by", "from", "as", "that", "this", "have", "has",
        "please", "hi", "hello", "dear", "sir", "madam", "thank", "thanks", "regards", "me", "what", "how", "when", "where"
    };

    public async Task<FaqMatchResult> MatchAsync(Email email, EmailClassification cls, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (string.IsNullOrWhiteSpace(cls.Intent) || cls.Intent.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            return await SaveAsync(email, null, null, 0, 0, "unknown-intent", ct);
        var candidates = await db.FaqQuestions
            .Include(q => q.Category).Include(q => q.Examples)
            .Where(q => q.CategoryId == cls.CategoryId && q.Intent == cls.Intent && q.LanguageCode == cls.Language &&
                        q.Category.IsActive && q.IsActive && q.ApprovalStatus == ApprovalStatus.Approved &&
                        q.EffectiveFrom <= now && (q.EffectiveTo == null || q.EffectiveTo > now))
            .ToListAsync(ct);

        if (candidates.Count == 0)
            return await SaveAsync(email, null, null, 0, 0, "no-candidate", ct);

        var text = HtmlText.Current(email) + " " + email.Subject;
        var query = Tokenize(text);
        if (Tokenize(HtmlText.Current(email)).Count < 3)
            return await SaveAsync(email, null, null, 0, 0, "insufficient-words", ct);
        var eligible = new List<FaqQuestion>();
        string? blockedStep = null;
        FaqQuestion? blockedFaq = null;

        foreach (var faq in candidates)
        {
            var exclusions = ReadJsonArray(faq.ExclusionConditions);
            if (exclusions.Any(e => text.Contains(e, StringComparison.OrdinalIgnoreCase)))
            { blockedStep ??= "exclusion-condition"; blockedFaq ??= faq; continue; }

            if (ReadJsonArray(faq.ApplicabilityConditions).Count > 0)
            { blockedStep ??= "applicability-unconfirmed"; blockedFaq ??= faq; continue; }

            if (ReadJsonArray(faq.RequiredInformation).Count > 0)
            { blockedStep ??= "required-information-missing"; blockedFaq ??= faq; continue; }

            eligible.Add(faq);
        }

        if (eligible.Count == 0)
            return await SaveAsync(email, blockedFaq, null, 0, 0, blockedStep ?? "no-candidate", ct);

        var lexical = eligible.ToDictionary(f => f.Id, f => LexicalScore(query, f));
        var semantic = await SemanticScoresAsync(email, eligible, ct);
        var useEmbeddings = semantic is not null;
        if (!useEmbeddings && (await new SettingsService(db).ModeAsync()).Equals("Automatic", StringComparison.OrdinalIgnoreCase))
            return await SaveAsync(email, null, null, 0, 0, "embeddings-unavailable", ct, "Unavailable");
        var scores = semantic ?? lexical;
        var method = useEmbeddings ? $"Embedding:{embeddings.Model}" : "Lexical";

        var ordered = eligible.Select(f => (Faq: f, Score: scores[f.Id])).OrderByDescending(x => x.Score).ToList();
        var best = ordered[0];
        var second = ordered.Count > 1 ? ordered[1].Score : 0;
        var margin = best.Score - second;
        var bestLexical = lexical[best.Faq.Id];

        var rule = await db.AutomationRules.FirstOrDefaultAsync(r => r.CategoryId == cls.CategoryId && r.LanguageCode == cls.Language, ct);
        // Keyword and cosine scores are on different scales, so each method has its own threshold.
        var minScore = useEmbeddings ? automation.Value.EmbeddingMinSimilarity : rule?.MinMatchScore ?? 0.80m;
        var minMargin = useEmbeddings ? automation.Value.EmbeddingMinMargin : 0.05m;
        if (best.Score < minScore)
            return await SaveAsync(email, best.Faq, rule, best.Score, margin, "match-below-threshold", ct, method, bestLexical, minScore);
        if (margin < minMargin)
            return await SaveAsync(email, best.Faq, rule, best.Score, margin, "ambiguous-match", ct, method, bestLexical, minScore);

        return await SaveAsync(email, best.Faq, rule, best.Score, margin, null, ct, method, bestLexical, minScore);
    }

    internal static decimal LexicalScore(List<string> query, FaqQuestion faq)
    {
        var docTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var example in faq.Examples) docTokens.UnionWith(Tokenize(example.ExampleText));
        docTokens.UnionWith(Tokenize(faq.CanonicalQuestion));
        if (query.Count == 0 || docTokens.Count == 0) return 0;
        var overlap = query.Count(t => docTokens.Contains(t));
        return (decimal)overlap / (query.Count + docTokens.Count - overlap);
    }

    /// <summary>
    /// Best cosine similarity per FAQ (its canonical question and examples), or null when embeddings cannot be used:
    /// not configured, any eligible FAQ has no stored embeddings for the current model, or the email could not be embedded.
    /// Automatic mode requires semantic scores for every eligible candidate.
    /// </summary>
    private async Task<Dictionary<long, decimal>?> SemanticScoresAsync(Email email, List<FaqQuestion> eligible, CancellationToken ct)
    {
        if (!embeddings.IsConfigured) return null;

        var ids = eligible.Select(f => f.Id).ToList();
        var model = embeddings.Model;
        var stored = await db.FaqEmbeddings.AsNoTracking()
            .Where(e => ids.Contains(e.QuestionId) && e.Model == model)
            .ToListAsync(ct);
        var byQuestion = stored.GroupBy(e => e.QuestionId).ToDictionary(g => g.Key, g => g.ToList());
        if (eligible.Any(f => !byQuestion.ContainsKey(f.Id))) return null;

        var queryVector = await embeddings.EmbedEmailAsync(email, ct);
        if (queryVector is null || !IsUsable(queryVector)) return null;
        foreach (var item in stored)
        {
            if (item.Dimensions != queryVector.Length || item.Vector.Length != queryVector.Length * sizeof(float) ||
                !IsUsable(VectorMath.FromBytes(item.Vector))) return null;
        }

        static bool IsUsable(float[] vector) => vector.All(float.IsFinite) && vector.Any(x => x != 0);

        return eligible.ToDictionary(
            f => f.Id,
            f => VectorMath.ToScore(byQuestion[f.Id].Max(e => VectorMath.Cosine(queryVector, VectorMath.FromBytes(e.Vector)))));
    }

    private async Task<FaqMatchResult> SaveAsync(Email email, FaqQuestion? faq, AutomationRule? rule, decimal score, decimal margin, string? failed,
        CancellationToken ct, string method = "Lexical", decimal? lexicalScore = null, decimal? threshold = null)
    {
        db.FaqMatches.Add(new FaqMatch
        {
            EmailId = email.Id, FaqId = faq?.FaqId ?? 0, FaqVersion = faq?.Version ?? 0,
            MatchScore = score, MarginToNext = margin, Accepted = failed is null, FailedStep = failed,
            ScoringMethod = method, LexicalScore = lexicalScore, ThresholdApplied = threshold
        });
        await db.SaveChangesAsync(ct);
        return new FaqMatchResult(failed is null, faq, rule, score, margin, failed, threshold, method);
    }

    private static List<string> Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new List<string>();
        return Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{M}\p{N}']+")
            .Select(m => m.Value.Trim('\''))
            .Where(w => w.Length > 2 && w.Any(char.IsLetter) && !StopWords.Contains(w)).Distinct()
            .ToList();
    }

    public static List<string> ReadJsonArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "[]") return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch (JsonException) { throw new InvalidDataException("Invalid FAQ conditions."); }
    }
}

public static class CaseHumanInvolvement
{
    public static Task<bool> ExistsAsync(AppDbContext db, long caseId, CancellationToken ct) =>
        db.Cases.AnyAsync(c =>
            c.Id == caseId &&
            (c.Status == CaseStatus.PendingHuman || c.Status == CaseStatus.InProgress ||
             c.Assignments.Any(a => a.UnassignedAt == null) ||
             c.Escalations.Any(e => e.Status != EscalationStatus.Resolved) ||
             db.OutgoingReplies.Any(r => r.CaseId == c.Id && r.ReplyType == ReplyType.Human)), ct);
}

public class DecisionEngine(AppDbContext db, SettingsService settings, Microsoft.Extensions.Options.IOptions<AutomationOptions> options)
{
    public async Task<ReplyDecision> DecideAsync(Email email, EmailClassification cls, FaqMatchResult match, CancellationToken ct, bool safetyUrgent = false, bool safetyTransactional = false)
    {
        var paused = await settings.IsPausedAsync();
        var mode = await settings.ModeAsync();
        var rule = match.Rule ?? await db.AutomationRules.FirstOrDefaultAsync(r => r.CategoryId == cls.CategoryId && r.LanguageCode == cls.Language, ct);
        var minConfidence = rule?.MinClassificationConfidence ?? 0.90m;
        var minMatch = match.Threshold ?? rule?.MinMatchScore ?? 0.80m;

        var today = DateTime.UtcNow.Date;
        var senderAutoRepliesToday = await db.OutgoingReplies
            .CountAsync(r => r.ReplyType == ReplyType.Auto && r.Email!.SenderAddress == email.SenderAddress && r.CreatedAt >= today, ct);
        var emailAlreadyReplied = await db.OutgoingReplies.AnyAsync(r => r.EmailId == email.Id && r.ReplyType == ReplyType.Auto, ct);
        var caseWithHuman = email.CaseId is long caseId &&
                            await CaseHumanInvolvement.ExistsAsync(db, caseId, ct);

        var checks = new
        {
            caseWithHuman,
            preFiltersPassed = !email.IsAutoGenerated && !email.IsSuppressed,
            automationPaused = paused,
            categoryAutomationEnabled = rule?.AutoReplyEnabled == true && (rule.Mode == AutomationMode.Automatic || mode.Equals("Shadow", StringComparison.OrdinalIgnoreCase)),
            languageSupported = match.Accepted,
            classificationPassed = cls.ConfidenceScore >= minConfidence,
            faqMatchPassed = match.Accepted && match.Score >= minMatch,
            singleIntent = !cls.MultipleIntents && !cls.HumanReviewSignal,
            safetyUrgent, safetyTransactional, scoringMethod = match.Method, observationOnly = email.ObservationOnly,
            attachments = email.HasAttachments,
            urgent = safetyUrgent || cls.Urgency == Priority.Urgent || cls.TravelWithinWindow,
            transactional = safetyTransactional || cls.RequestsTransaction,
            sensitive = cls.SensitiveContent,
            requiredInformationPresent = match.Accepted,
            withinReplyLimits = !emailAlreadyReplied && senderAutoRepliesToday < await settings.DailyReplyLimitAsync(),
            mode,
            thresholds = new { classification = minConfidence, match = minMatch }
        };

        var decision = DecisionType.AutoReply;
        var reason = "ALL_CHECKS_PASSED";
        if (checks.caseWithHuman) { decision = DecisionType.Escalate; reason = "CASE_WITH_HUMAN"; }
        else if (checks.preFiltersPassed is false) { decision = DecisionType.Ignore; reason = "PRE_FILTER_FAILED"; }
        else if (paused) { decision = DecisionType.Hold; reason = "AUTOMATION_PAUSED"; }
        else if (checks.attachments) { decision = DecisionType.Escalate; reason = "ATTACHMENT"; }
        else if (checks.urgent) { decision = DecisionType.Escalate; reason = "URGENT"; }
        else if (checks.transactional) { decision = DecisionType.Escalate; reason = "TRANSACTIONAL_REQUEST"; }
        else if (!match.Method.StartsWith("Embedding:", StringComparison.Ordinal)) { decision = DecisionType.Escalate; reason = match.FailedStep ?? "EMBEDDINGS_REQUIRED"; }
        else if (mode.Equals("HumanApprovedDrafts", StringComparison.OrdinalIgnoreCase)) { decision = DecisionType.Escalate; reason = "DRAFT_APPROVAL_REQUIRED"; }
        else if (!checks.categoryAutomationEnabled) { decision = DecisionType.Escalate; reason = "CATEGORY_NOT_ENABLED"; }
        else if (!checks.classificationPassed) { decision = DecisionType.Escalate; reason = "LOW_CONFIDENCE"; }
        else if (!checks.faqMatchPassed) { decision = DecisionType.Escalate; reason = match.FailedStep ?? "NO_SAFE_MATCH"; }
        else if (checks.sensitive) { decision = DecisionType.Escalate; reason = "SENSITIVE_CONTENT"; }
        else if (!checks.singleIntent) { decision = DecisionType.Escalate; reason = cls.MultipleIntents ? "MULTIPLE_INTENTS" : "HUMAN_REVIEW_SIGNAL"; }
        else if (!checks.withinReplyLimits) { decision = DecisionType.Escalate; reason = "REPLY_LIMIT_REACHED"; }
        else if (match.Faq is null) { decision = DecisionType.Escalate; reason = "NO_SAFE_MATCH"; }

        var record = new ReplyDecision
        {
            EmailId = email.Id, Decision = decision, ReasonCode = reason,
            ChecksJson = JsonSerializer.Serialize(checks), PolicyVersion = options.Value.PolicyVersion,
            FaqId = decision == DecisionType.AutoReply ? match.Faq!.FaqId : null,
            FaqVersion = decision == DecisionType.AutoReply ? match.Faq!.Version : null
        };
        db.ReplyDecisions.Add(record);
        await db.SaveChangesAsync(ct);
        return record;
    }
}
