using System.Data;
using System.Text.Json;
using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Services;

public class SettingsService(AppDbContext db)
{
    public Task<string?> GetAsync(string key) =>
        db.SystemSettings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync();

    public async Task SetAsync(string key, string value, string? actor = null)
    {
        var setting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (setting is null) db.SystemSettings.Add(new SystemSetting { Key = key, Value = value, UpdatedBy = actor });
        else { setting.Value = value; setting.UpdatedBy = actor; setting.UpdatedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync();
    }

    public async Task<bool> IsPausedAsync() =>
        string.Equals(await GetAsync("automation.paused"), "true", StringComparison.OrdinalIgnoreCase);

    public async Task<string> ModeAsync() =>
        await GetAsync("automation.mode") ?? "Shadow";

    public async Task<bool> IsShadowAsync() =>
        (await ModeAsync()).Equals("Shadow", StringComparison.OrdinalIgnoreCase);

    public async Task<bool> CanSendAsync() =>
        (await ModeAsync()).Equals("Automatic", StringComparison.OrdinalIgnoreCase) && !await IsPausedAsync();

    public async Task<int> SlaMinutesAsync(Priority priority)
    {
        var raw = await GetAsync($"sla.{priority}.minutes");
        return int.TryParse(raw, out var minutes) ? minutes : priority switch { Priority.Urgent => 30, Priority.High => 240, Priority.Low => 1440, _ => 480 };
    }

    public async Task<int> DailyReplyLimitAsync() =>
        int.TryParse(await GetAsync("reply.daily.limit"), out var v) ? v : 3;

    public async Task<int> ReopenWindowDaysAsync() =>
        int.TryParse(await GetAsync("reopen.window.days"), out var v) ? v : 14;

    public async Task<int> MaxDeliveryAsync() =>
        int.TryParse(await GetAsync("max.delivery.count"), out var v) ? v : 5;

    public async Task<int> KnowledgeBaseVersionAsync() =>
        int.TryParse(await GetAsync("knowledgebase.version"), out var v) ? v : 1;

    public async Task IncrementKnowledgeBaseVersionAsync(string? actor = null)
    {
        var current = await KnowledgeBaseVersionAsync();
        await SetAsync("knowledgebase.version", (current + 1).ToString(), actor);
    }
}

public class AuditService(AppDbContext db)
{
    public async Task WriteAsync(string? actorId, string action, string entityType, long entityId,
        string? previous = null, string? newValue = null, string? correlationId = null, string? details = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorId = actorId, Action = action, EntityType = entityType, EntityId = entityId,
            PreviousValue = previous, NewValue = newValue, CorrelationId = correlationId, Details = details
        });
        await db.SaveChangesAsync();
    }
}

public class HistoryService(AppDbContext db)
{
    public async Task CaseAsync(long? caseId, long? emailId, string eventType, string? previous, string? next,
        string actorType = "System", string? actorId = null, string? reason = null,
        string? correlationId = null, string? details = null, long? assignmentId = null, string entityType = "Case", long? entityId = null)
    {
        db.CaseHistory.Add(new CaseHistory
        {
            CaseId = caseId, EmailId = emailId, EntityType = entityType, EntityId = entityId ?? caseId ?? 0,
            EventType = eventType, PreviousStatus = previous, NewStatus = next,
            ActorType = actorType, ActorId = actorId, Reason = reason,
            CorrelationId = correlationId, Details = details, AssignmentId = assignmentId
        });
        await db.SaveChangesAsync();
    }
}

public class ReferenceNumberGenerator(AppDbContext db, Microsoft.Extensions.Options.IOptions<AutomationOptions> options)
{
    public async Task<string> NextAsync(CancellationToken ct = default)
    {
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // A retry must read the committed counter again after rollback.
            foreach (var entry in db.ChangeTracker.Entries<ReferenceCounter>().ToList())
                entry.State = EntityState.Detached;
            var year = DateTime.UtcNow.Year;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var counter = db.Database.IsSqlServer()
                ? await db.ReferenceCounters.FromSqlInterpolated(
                    $"SELECT * FROM dbo.ReferenceCounters WITH (UPDLOCK, HOLDLOCK) WHERE [Year] = {year}").SingleOrDefaultAsync(ct)
                : await db.ReferenceCounters.SingleOrDefaultAsync(c => c.Year == year, ct);
            if (counter is null)
            {
                counter = new ReferenceCounter { Year = year, LastValue = 0 };
                db.ReferenceCounters.Add(counter);
                await db.SaveChangesAsync(ct);
            }

            await db.ReferenceCounters
                .Where(c => c.Year == year)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastValue, c => c.LastValue + 1), ct);
            var value = await db.ReferenceCounters.Where(c => c.Year == year).Select(c => c.LastValue).FirstAsync(ct);
            await tx.CommitAsync(ct);
            return ReferenceNumber.Format(options.Value.ReferencePrefix, year, value);
        });
    }
}

public class SuppressionService(AppDbContext db)
{
    public Task<List<string>> ActiveEntriesAsync(CancellationToken ct = default) =>
        db.SenderSuppressions.Where(s => s.ExpiresAt == null || s.ExpiresAt > DateTime.UtcNow)
            .Select(s => s.AddressOrDomain.ToLowerInvariant()).ToListAsync(ct);
}

public class ClassificationResult
{
    public string Category { get; set; } = "Other";
    public string Intent { get; set; } = "Unknown";
    public string Language { get; set; } = "en";
    public decimal LanguageConfidence { get; set; }
    public decimal Confidence { get; set; }
    public bool HumanReviewSignal { get; set; }
    public bool RequestsTransaction { get; set; }
    public bool SensitiveContent { get; set; }
    public bool MultipleIntents { get; set; }
    public string Urgency { get; set; } = "normal";
    public bool TravelWithinWindow { get; set; }
}

public class ClassificationValidator
{
    private static readonly string[] Languages = { "en", "si", "ta", "si-Latn", "ta-Latn", "mixed", "other" };
    private static readonly string[] Urgencies = { "normal", "high", "urgent" };

    public static (ClassificationResult? Result, string? Error) Parse(string json, ISet<string> categories, ISet<string> intents)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, "Output is not a JSON object.");

            string[] required = { "category", "intent", "language", "languageConfidence", "confidence", "humanReviewSignal",
                "requestsTransaction", "sensitiveContent", "multipleIntents", "urgency", "travelWithinWindow" };
            var props = root.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            var missing = required.Where(r => !props.Contains(r)).ToList();
            var extra = props.Where(p => !required.Contains(p)).ToList();
            if (missing.Count > 0 || extra.Count > 0)
                return (null, $"Schema mismatch. Missing: [{string.Join(",", missing)}]. Unexpected: [{string.Join(",", extra)}].");

            var result = new ClassificationResult
            {
                Category = root.GetProperty("category").GetString() ?? "",
                Intent = root.GetProperty("intent").GetString() ?? "",
                Language = root.GetProperty("language").GetString() ?? "",
                LanguageConfidence = root.GetProperty("languageConfidence").GetDecimal(),
                Confidence = root.GetProperty("confidence").GetDecimal(),
                HumanReviewSignal = root.GetProperty("humanReviewSignal").GetBoolean(),
                RequestsTransaction = root.GetProperty("requestsTransaction").GetBoolean(),
                SensitiveContent = root.GetProperty("sensitiveContent").GetBoolean(),
                MultipleIntents = root.GetProperty("multipleIntents").GetBoolean(),
                Urgency = root.GetProperty("urgency").GetString() ?? "",
                TravelWithinWindow = root.GetProperty("travelWithinWindow").GetBoolean()
            };

            if (!categories.Contains(result.Category)) return (null, $"Unknown category '{result.Category}'.");
            if (!intents.Contains(result.Intent) && result.Intent != "Unknown") return (null, $"Unknown intent '{result.Intent}'.");
            if (!Languages.Contains(result.Language)) return (null, $"Unknown language '{result.Language}'.");
            if (!Urgencies.Contains(result.Urgency)) return (null, $"Unknown urgency '{result.Urgency}'.");
            if (result.Confidence is < 0 or > 1) return (null, "confidence must be between 0 and 1.");
            if (result.LanguageConfidence is < 0 or > 1) return (null, "languageConfidence must be between 0 and 1.");

            return (result, null);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            return (null, "Malformed JSON: " + ex.Message);
        }
    }
}
