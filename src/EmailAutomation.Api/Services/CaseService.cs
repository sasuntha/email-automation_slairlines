using System.Text.Json;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Services;

public record CaseMatchResult(Case Case, string Method, bool Created, bool ParticipantMismatch, bool PossibleDuplicate);

public class CaseService(AppDbContext db, ReferenceNumberGenerator references, HistoryService history)
{
    public async Task<CaseMatchResult> MatchOrCreateAsync(Email email, CancellationToken ct)
    {
        var sender = email.SenderAddress.Trim().ToLowerInvariant();
        var text = $"{email.Subject}\n{HtmlText.Current(email)}";

        if (string.IsNullOrWhiteSpace(sender))
            return new CaseMatchResult(await CreateNewAsync(email, ct), "MissingSender", true, false, false);

        if (ReferenceNumber.TryParse(text, out var reference))
        {
            var byRef = await db.Cases.FirstOrDefaultAsync(c => c.ReferenceNo == reference, ct);
            if (byRef is not null)
            {
                if (byRef.Status == CaseStatus.Closed && !string.IsNullOrWhiteSpace(email.ConversationId))
                {
                    var linked = await db.EmailThreads.Where(t => t.ConversationId == email.ConversationId &&
                        t.Case.RelatedCaseId == byRef.Id).Select(t => t.Case).SingleOrDefaultAsync(ct);
                    if (linked is not null && await IsAuthorisedParticipantAsync(linked.Id, sender, ct))
                        return await AttachAsync(linked, email, "LinkedConversation", ct);
                }
                if (await IsAuthorisedParticipantAsync(byRef.Id, sender, ct))
                    return await AttachAsync(byRef, email, "ReferenceNumber", ct);
                return new CaseMatchResult(await CreateProvisionalAsync(email, reference, "ParticipantMismatch", ct), "ParticipantMismatch", true, true, false);
            }
        }

        if (!string.IsNullOrWhiteSpace(email.ConversationId))
        {
            var thread = await db.EmailThreads.Include(t => t.Case)
                .FirstOrDefaultAsync(t => t.ConversationId == email.ConversationId, ct);
            if (thread is not null)
            {
                if (await IsAuthorisedParticipantAsync(thread.CaseId, sender, ct))
                    return await AttachAsync(thread.Case, email, "ConversationId", ct);
                return new CaseMatchResult(await CreateProvisionalAsync(email, thread.Case.ReferenceNo, "ParticipantMismatch", ct), "ParticipantMismatch", true, true, false);
            }
        }

        var headerIds = new List<string>();
        if (!string.IsNullOrWhiteSpace(email.InReplyTo)) headerIds.Add(email.InReplyTo.Trim());
        if (!string.IsNullOrWhiteSpace(email.References))
            headerIds.AddRange(email.References.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (headerIds.Count > 0)
        {
            var parent = await db.Emails.Include(e => e.Case)
                .FirstOrDefaultAsync(e => e.InternetMessageId != null && headerIds.Contains(e.InternetMessageId), ct);
            if (parent?.Case is not null)
            {
                if (await IsAuthorisedParticipantAsync(parent.Case.Id, sender, ct))
                    return await AttachAsync(parent.Case, email, "InternetMessageHeaders", ct);
                return new CaseMatchResult(await CreateProvisionalAsync(email, parent.Case.ReferenceNo, "ParticipantMismatch", ct), "ParticipantMismatch", true, true, false);
            }
        }

        var reopenDays = 14;
        if (int.TryParse(await db.SystemSettings.Where(s => s.Key == "reopen.window.days").Select(s => s.Value).FirstOrDefaultAsync(ct), out var days))
            reopenDays = days;
        var cutoff = DateTime.UtcNow.AddDays(-reopenDays);
        var similar = await db.Cases
            .Include(c => c.Participants).Include(c => c.Emails).AsSplitQuery()
            .Where(c => c.Status != CaseStatus.Closed && (c.ResolvedAt == null || c.ResolvedAt > cutoff))
            .Where(c => c.Participants.Any(p => p.EmailAddress.ToLower() == sender && p.AuthorisationStatus == AuthorisationStatus.Authorised))
            .ToListAsync(ct);
        var normalizedSubject = NormalizeSubject(email.Subject);
        var candidate = similar.FirstOrDefault(c => NormalizeSubject(c.Emails.FirstOrDefault()?.Subject ?? "") == normalizedSubject && normalizedSubject.Length > 3);
        if (candidate is not null)
            return new CaseMatchResult(await CreateProvisionalAsync(email, candidate.ReferenceNo, "SenderSubjectFallback", ct), "SenderSubjectFallback", true, false, true);

        return new CaseMatchResult(await CreateNewAsync(email, ct), "NewCase", true, false, false);
    }

    public async Task<bool> IsAuthorisedParticipantAsync(long caseId, string emailAddress, CancellationToken ct) =>
        await db.CaseParticipants.AnyAsync(p => p.CaseId == caseId &&
            p.EmailAddress.ToLower() == emailAddress.ToLower() &&
            p.AuthorisationStatus == AuthorisationStatus.Authorised, ct);

    public async Task<Case> CreateNewAsync(Email email, CancellationToken ct, long? relatedCaseId = null)
    {
        var reference = await references.NextAsync();
        var case_ = new Case
        {
            RelatedCaseId = relatedCaseId,
            ReferenceNo = reference,
            PrimaryContactEmail = email.SenderAddress,
            Language = "en",
            Status = CaseStatus.New,
            OpenedAt = DateTime.UtcNow
        };
        db.Cases.Add(case_);
        await db.SaveChangesAsync(ct);

        AddParticipants(case_, email, authorised: true);
        await db.SaveChangesAsync(ct);
        email.CaseId = case_.Id;
        await db.SaveChangesAsync(ct);

        await EnsureThreadAsync(case_.Id, email.ConversationId, ct, relatedCaseId);
        await history.CaseAsync(case_.Id, email.Id, "CaseCreated", null, CaseStatus.New.ToString(),
            "System", null, "First message for the issue", email.CorrelationId, $"Reference {reference}", entityType: "Case", entityId: case_.Id);
        return case_;
    }

    public async Task ApplyClassificationAsync(long caseId, long? categoryId, Priority priority, string language, CancellationToken ct)
    {
        var case_ = await db.Cases.FirstAsync(c => c.Id == caseId, ct);
        case_.CategoryId = categoryId;
        case_.Priority = priority;
        case_.Language = language;
        await db.SaveChangesAsync(ct);
    }

    public async Task SetStatusAsync(long caseId, CaseStatus to, string actorType, string? actorId, string? reason, CancellationToken ct)
    {
        var case_ = await db.Cases.FirstAsync(c => c.Id == caseId, ct);
        var from = case_.Status;
        if (from == to) return;
        if (!StatusRules.CanTransition(from, to))
            throw new InvalidOperationException($"INVALID_TRANSITION:{from}:{to}");
        case_.Status = to;
        if (to is CaseStatus.Resolved or CaseStatus.Closed) case_.ResolvedAt ??= DateTime.UtcNow;
        if (to == CaseStatus.Reopened) case_.ReopenCount++;
        await db.SaveChangesAsync(ct);
        await history.CaseAsync(caseId, null, "StatusChanged", from.ToString(), to.ToString(), actorType, actorId, reason, null, null, entityType: "Case", entityId: caseId);
    }

    public async Task<Case> CreateProvisionalAsync(Email email, string possibleDuplicateOf, string method, CancellationToken ct)
    {
        var case_ = await CreateNewAsync(email, ct);
        case_.PossibleDuplicateOf = possibleDuplicateOf;
        await db.SaveChangesAsync(ct);
        await history.CaseAsync(case_.Id, email.Id, "PossibleDuplicate", null, case_.Status.ToString(),
            "System", null, $"Matched by {method}; possible duplicate of {possibleDuplicateOf}", email.CorrelationId,
            $"Potential duplicate of {possibleDuplicateOf}", entityType: "Case", entityId: case_.Id);
        return case_;
    }

    private async Task<CaseMatchResult> AttachAsync(Case case_, Email email, string method, CancellationToken ct)
    {
        email.CaseId = case_.Id;
        await db.SaveChangesAsync(ct);
        await EnsureThreadAsync(case_.Id, email.ConversationId, ct);

        var reopened = false;
        var previousStatus = case_.Status;
        if (case_.Status == CaseStatus.AwaitingCustomer)
        {
            case_.Status = CaseStatus.Reopened;
            case_.ReopenCount++;
            await db.SaveChangesAsync(ct);
            reopened = true;
        }
        else if (case_.Status is CaseStatus.Answered or CaseStatus.Resolved)
        {
            var reopenDays = 14;
            if (int.TryParse(await db.SystemSettings.Where(s => s.Key == "reopen.window.days").Select(s => s.Value).FirstOrDefaultAsync(ct), out var days))
                reopenDays = days;
            var referenceTime = case_.ResolvedAt ?? case_.OpenedAt;
            if (referenceTime > DateTime.UtcNow.AddDays(-reopenDays))
            {
                case_.Status = CaseStatus.Reopened;
                case_.ReopenCount++;
                await db.SaveChangesAsync(ct);
                reopened = true;
            }
        }

        await history.CaseAsync(case_.Id, email.Id, reopened ? "CaseReopened" : "EmailAttached",
            previousStatus.ToString(), case_.Status.ToString(),
            "System", null, $"Matched by {method}", email.CorrelationId, $"Email {email.Id} attached by {method}",
            entityType: "Case", entityId: case_.Id);
        return new CaseMatchResult(case_, method, false, false, false);
    }

    private async Task EnsureThreadAsync(long caseId, string? conversationId, CancellationToken ct, long? relatedCaseId = null)
    {
        if (string.IsNullOrWhiteSpace(conversationId)) return;
        var mapping = await db.EmailThreads.SingleOrDefaultAsync(t => t.ConversationId == conversationId, ct);
        if (mapping is not null)
        {
            if (mapping.CaseId == relatedCaseId)
            {
                mapping.CaseId = caseId;
                await db.SaveChangesAsync(ct);
            }
            return;
        }
        db.EmailThreads.Add(new EmailThread { ConversationId = conversationId, CaseId = caseId });
        await db.SaveChangesAsync(ct);
    }

    private static void AddParticipants(Case case_, Email email, bool authorised)
    {
        case_.Participants.Add(new CaseParticipant
        {
            EmailAddress = email.SenderAddress,
            DisplayName = email.SenderName,
            Role = ParticipantRole.Sender,
            AuthorisationStatus = authorised ? AuthorisationStatus.Authorised : AuthorisationStatus.CopiedNotAuthorised,
            AddedFrom = "first-email"
        });
        foreach (var address in SplitAddresses(email.Recipients))
        {
            if (case_.Participants.Any(p => p.EmailAddress.Equals(address, StringComparison.OrdinalIgnoreCase))) continue;
            case_.Participants.Add(new CaseParticipant
            {
                EmailAddress = address,
                Role = ParticipantRole.Cc,
                AuthorisationStatus = AuthorisationStatus.CopiedNotAuthorised,
                AddedFrom = "first-email"
            });
        }
    }

    public static IEnumerable<string> SplitAddresses(string recipients)
    {
        if (string.IsNullOrWhiteSpace(recipients)) yield break;
        foreach (var part in recipients.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var address = part.Trim();
            if (address.Contains('@')) yield return address;
        }
    }

    private static string NormalizeSubject(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject)) return "";
        var s = subject.ToLowerInvariant();
        s = System.Text.RegularExpressions.Regex.Replace(s, @"^(re|fw|fwd)\s*:\s*", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[ref:\s*[A-Z]{2,5}-\d{4}-\d{6}\]", "");
        return s.Trim();
    }

    public async Task ResolveAsync(long caseId, string actorId, string resolutionReason, CancellationToken ct)
    {
        var pending = await db.Emails.CountAsync(e => e.CaseId == caseId &&
            (e.ProcessingStatus == EmailProcessingStatus.Queued || e.ProcessingStatus == EmailProcessingStatus.Processing), ct);
        if (pending > 0) throw new InvalidOperationException("CASE_HAS_PENDING_MESSAGES");

        var case_ = await db.Cases.FirstAsync(c => c.Id == caseId, ct);
        await SetStatusAsync(caseId, CaseStatus.Resolved, "User", actorId, resolutionReason, ct);
        case_.ResolvedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var escalations = await db.HumanEscalations.Where(e => e.CaseId == caseId && e.Status != EscalationStatus.Resolved).ToListAsync(ct);
        foreach (var escalation in escalations)
        {
            escalation.Status = EscalationStatus.Resolved;
            escalation.ResolvedAt = DateTime.UtcNow;
            escalation.ResolvedBy = actorId;
            escalation.ResolutionReason = resolutionReason;
        }
        var assignments = await db.CaseAssignments.Where(a => a.CaseId == caseId && a.UnassignedAt == null).ToListAsync(ct);
        foreach (var assignment in assignments)
        {
            assignment.UnassignedAt = DateTime.UtcNow;
            assignment.ChangeReason = "Case resolved";
        }
        await db.SaveChangesAsync(ct);
    }
}
