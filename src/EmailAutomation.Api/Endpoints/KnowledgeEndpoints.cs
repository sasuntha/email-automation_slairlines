using System.Security.Claims;
using System.Text.Json;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Endpoints;

public static class KnowledgeEndpoints
{
    public static IEndpointRouteBuilder MapKnowledgeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/faqs", async (string? query, long? categoryId, string? status, string? language, AppDbContext db, CancellationToken ct) =>
        {
            var q = db.FaqQuestions.AsNoTracking().Include(x => x.Category).Include(x => x.Examples).AsQueryable();
            if (!string.IsNullOrWhiteSpace(query))
                q = q.Where(x => x.CanonicalQuestion.Contains(query) || x.Intent.Contains(query) || x.ApprovedAnswer.Contains(query));
            if (categoryId.HasValue) q = q.Where(x => x.CategoryId == categoryId);
            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ApprovalStatus>(status, true, out var st)) q = q.Where(x => x.ApprovalStatus == st);
            if (!string.IsNullOrWhiteSpace(language)) q = q.Where(x => x.LanguageCode == language);
            var items = await q.OrderByDescending(x => x.FaqId).ThenByDescending(x => x.Version)
                .Select(x => new FaqItem(x.Id, x.FaqId, x.Version, x.Category.Name, x.Intent, x.CanonicalQuestion,
                    x.ApprovedAnswer, x.LanguageCode, x.ApprovalStatus.ToString(), x.IsActive, x.EffectiveFrom, x.EffectiveTo,
                    x.CreatedBy, x.Examples.Select(e => e.ExampleText).ToArray(),
                    x.RequiredInformation, x.ExclusionConditions, x.ApplicabilityConditions))
                .ToListAsync(ct);
            return Results.Ok(new { items });
        }).RequireAuthorization("AnyStaff");

        app.MapPost("/api/faqs", async ([FromBody] FaqCreateRequest body, ClaimsPrincipal user, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.CanonicalQuestion) || string.IsNullOrWhiteSpace(body.ApprovedAnswer) || string.IsNullOrWhiteSpace(body.Intent))
                return ApiError.Result("VALIDATION_FAILED", "intent, canonicalQuestion and approvedAnswer are required.", 400);
            var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == body.CategoryId, ct);
            if (category is null) return ApiError.Result("VALIDATION_FAILED", "Unknown category.", 400);

            long faqId;
            int version;
            if (body.FaqId is > 0)
            {
                faqId = body.FaqId.Value;
                version = await db.FaqQuestions.Where(q => q.FaqId == faqId && q.LanguageCode == body.LanguageCode).MaxAsync(q => (int?)q.Version, ct) + 1 ?? 1;
            }
            else
            {
                faqId = (await db.FaqQuestions.MaxAsync(q => (long?)q.FaqId, ct) ?? 0) + 1;
                version = 1;
            }

            var faq = new FaqQuestion
            {
                FaqId = faqId, Version = version, CategoryId = body.CategoryId, Intent = body.Intent.Trim(),
                CanonicalQuestion = body.CanonicalQuestion.Trim(), ApprovedAnswer = body.ApprovedAnswer.Trim(),
                LanguageCode = string.IsNullOrWhiteSpace(body.LanguageCode) ? "en" : body.LanguageCode,
                ApplicabilityConditions = NormalizeJson(body.ApplicabilityConditions),
                RequiredInformation = NormalizeJson(body.RequiredInformation),
                ExclusionConditions = NormalizeJson(body.ExclusionConditions),
                ApprovalStatus = ApprovalStatus.Draft, IsActive = false, CreatedBy = user.Identity?.Name ?? "unknown",
                CreatedAt = DateTime.UtcNow
            };
            foreach (var example in body.Examples.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct())
                faq.Examples.Add(new FaqExample { ExampleText = example.Trim(), LanguageCode = faq.LanguageCode });
            db.FaqQuestions.Add(faq);
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(user.Identity?.Name, "FAQ_DRAFT_CREATED", "Faq", faq.Id, null, $"{faq.FaqId} v{faq.Version}");
            return Results.Created($"/api/faqs/{faq.Id}", new { id = faq.Id, faqId = faq.FaqId, version = faq.Version, status = faq.ApprovalStatus.ToString() });
        }).RequireAuthorization("KbWrite");

        app.MapPut("/api/faqs/{id:long}", async (long id, [FromBody] FaqCreateRequest body, ClaimsPrincipal user, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var faq = await db.FaqQuestions.Include(x => x.Examples).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (faq is null) return ApiError.Result("NOT_FOUND", "FAQ not found.", 404);
            if (faq.ApprovalStatus == ApprovalStatus.Approved)
                return ApiError.Result("INVALID_TRANSITION", "Approved versions are immutable. Create a new version instead.", 409);
            if (string.IsNullOrWhiteSpace(body.CanonicalQuestion) || string.IsNullOrWhiteSpace(body.ApprovedAnswer))
                return ApiError.Result("VALIDATION_FAILED", "canonicalQuestion and approvedAnswer are required.", 400);

            faq.CategoryId = body.CategoryId;
            faq.Intent = body.Intent.Trim();
            faq.CanonicalQuestion = body.CanonicalQuestion.Trim();
            faq.ApprovedAnswer = body.ApprovedAnswer.Trim();
            faq.LanguageCode = string.IsNullOrWhiteSpace(body.LanguageCode) ? faq.LanguageCode : body.LanguageCode;
            faq.ApplicabilityConditions = NormalizeJson(body.ApplicabilityConditions);
            faq.RequiredInformation = NormalizeJson(body.RequiredInformation);
            faq.ExclusionConditions = NormalizeJson(body.ExclusionConditions);
            faq.Examples.Clear();
            foreach (var example in body.Examples.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct())
                faq.Examples.Add(new FaqExample { ExampleText = example.Trim(), LanguageCode = faq.LanguageCode });
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(user.Identity?.Name, "FAQ_DRAFT_EDITED", "Faq", faq.Id, null, $"{faq.FaqId} v{faq.Version}");
            return Results.Ok(new { id = faq.Id, version = faq.Version, status = faq.ApprovalStatus.ToString() });
        }).RequireAuthorization("KbWrite");

        app.MapPost("/api/faqs/{id:long}/approve", async (long id, ClaimsPrincipal user, AppDbContext db,
            SettingsService settings, AuditService audit, EmbeddingService embeddings, ILoggerFactory loggers, CancellationToken ct) =>
        {
            var faq = await db.FaqQuestions.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (faq is null) return ApiError.Result("NOT_FOUND", "FAQ not found.", 404);
            var actor = user.Identity?.Name ?? "unknown";
            if (string.Equals(faq.CreatedBy, actor, StringComparison.OrdinalIgnoreCase) && !user.IsInRole("Administrator"))
                return ApiError.Result("FORBIDDEN", "The editor who drafted this version cannot approve it.", 403);
            if (faq.ApprovalStatus == ApprovalStatus.Approved) return ApiError.Result("INVALID_TRANSITION", "This version is already approved.", 409);

            var previous = await db.FaqQuestions.Where(x => x.FaqId == faq.FaqId && x.LanguageCode == faq.LanguageCode &&
                x.Id != faq.Id && x.ApprovalStatus == ApprovalStatus.Approved).ToListAsync(ct);
            foreach (var old in previous) { old.ApprovalStatus = ApprovalStatus.Retired; old.IsActive = false; }
            faq.ApprovalStatus = ApprovalStatus.Approved;
            faq.IsActive = true;
            faq.EffectiveFrom = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await settings.IncrementKnowledgeBaseVersionAsync(actor);
            await audit.WriteAsync(actor, "FAQ_APPROVED", "Faq", faq.Id, null, $"{faq.FaqId} v{faq.Version}");

            // Approved versions are immutable, so embeddings are created once, here. If this fails the FAQ is still approved;
            // matching falls back to keyword scoring until POST /api/faqs/embeddings/backfill is run.
            var embeddingsIndexed = 0;
            try { embeddingsIndexed = await embeddings.IndexQuestionAsync(faq, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                loggers.CreateLogger("Knowledge").LogWarning(ex, "Could not index embeddings for FAQ {FaqId} v{Version}", faq.FaqId, faq.Version);
            }
            return Results.Ok(new { id = faq.Id, status = faq.ApprovalStatus.ToString(), effectiveFrom = faq.EffectiveFrom, embeddingsIndexed });
        }).RequireAuthorization("KbApprove");

        app.MapPost("/api/faqs/{id:long}/retire", async (long id, ClaimsPrincipal user, AppDbContext db, SettingsService settings, AuditService audit, CancellationToken ct) =>
        {
            var faq = await db.FaqQuestions.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (faq is null) return ApiError.Result("NOT_FOUND", "FAQ not found.", 404);
            faq.ApprovalStatus = ApprovalStatus.Retired;
            faq.IsActive = false;
            await db.SaveChangesAsync(ct);
            await settings.IncrementKnowledgeBaseVersionAsync(user.Identity?.Name);
            await audit.WriteAsync(user.Identity?.Name, "FAQ_RETIRED", "Faq", faq.Id, null, $"{faq.FaqId} v{faq.Version}");
            return Results.Ok(new { status = faq.ApprovalStatus.ToString() });
        }).RequireAuthorization("KbApprove");

        app.MapPost("/api/faqs/embeddings/backfill", async (ClaimsPrincipal user, EmbeddingService embeddings, AuditService audit, CancellationToken ct) =>
        {
            if (!embeddings.IsConfigured)
                return ApiError.Result("NOT_CONFIGURED", "No AI key is configured, so embeddings cannot be created.", 409);
            var indexed = await embeddings.BackfillAsync(ct);
            await audit.WriteAsync(user.Identity?.Name, "FAQ_EMBEDDINGS_BACKFILLED", "Faq", 0, null, $"{indexed} versions, model {embeddings.Model}");
            return Results.Ok(new { indexed, model = embeddings.Model });
        }).RequireAuthorization("AdminOnly");

        app.MapGet("/api/categories", async (AppDbContext db, CancellationToken ct) =>
        {
            var items = await db.Categories.OrderBy(c => c.Name).Select(c => new
            {
                c.Id, c.Name, c.Description, c.IsActive, c.ReplyAllAllowed,
                FaqCount = db.FaqQuestions.Count(q => q.CategoryId == c.Id && q.ApprovalStatus == ApprovalStatus.Approved)
            }).ToListAsync(ct);
            return Results.Ok(new { items });
        }).RequireAuthorization("AnyStaff");

        app.MapPut("/api/categories/{id:long}", async (long id, [FromBody] CategoryUpdate body, ClaimsPrincipal user, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (category is null) return ApiError.Result("NOT_FOUND", "Category not found.", 404);
            category.ReplyAllAllowed = body.ReplyAllAllowed;
            category.IsActive = body.IsActive;
            category.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(user.Identity?.Name, "CATEGORY_UPDATED", "Category", id, null, JsonSerializer.Serialize(body));
            return Results.Ok(new { updated = true });
        }).RequireAuthorization("AdminOnly");

        return app;
    }

    private static string? NormalizeJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            using var doc = JsonDocument.Parse(value);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return JsonSerializer.Serialize(new[] { value.Trim() });
            return JsonSerializer.Serialize(doc.RootElement.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0));
        }
        catch (JsonException) { return JsonSerializer.Serialize(new[] { value.Trim() }); }
    }

    public sealed record CategoryUpdate(bool ReplyAllAllowed, bool IsActive);
}

public static class OperationsEndpoints
{
    public static IEndpointRouteBuilder MapOperationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/automation/rules", async (AppDbContext db, CancellationToken ct) =>
        {
            var rules = await db.AutomationRules.AsNoTracking().Include(r => r.Category).ToListAsync(ct);
            var categories = await db.Categories.Where(c => c.IsActive).OrderBy(c => c.Name).ToListAsync(ct);
            var settings = await db.SystemSettings.ToListAsync(ct);
            return Results.Ok(new
            {
                mode = settings.FirstOrDefault(s => s.Key == "automation.mode")?.Value ?? "Shadow",
                paused = string.Equals(settings.FirstOrDefault(s => s.Key == "automation.paused")?.Value, "true", StringComparison.OrdinalIgnoreCase),
                rules = rules.Select(r => new
                {
                    r.Id, CategoryId = r.CategoryId, Category = r.Category != null ? r.Category.Name : null,
                    r.LanguageCode, r.AutoReplyEnabled, r.MinClassificationConfidence, r.MinMatchScore, Mode = r.Mode.ToString()
                }),
                categories = categories.Select(c => new { c.Id, c.Name })
            });
        }).RequireAuthorization("AnyStaff");

        app.MapPut("/api/admin/automation/rules", async ([FromBody] List<RuleUpdate> body, ClaimsPrincipal user, AppDbContext db, SettingsService settings, AuditService audit, CancellationToken ct) =>
        {
            if (body is null || body.Count == 0) return ApiError.Result("VALIDATION_FAILED", "At least one rule is required.", 400);
            foreach (var item in body)
            {
                var rule = await db.AutomationRules.FirstOrDefaultAsync(r => r.CategoryId == item.CategoryId && r.LanguageCode == item.LanguageCode, ct);
                if (rule is null)
                {
                    rule = new AutomationRule { CategoryId = item.CategoryId, QuestionId = item.QuestionId, LanguageCode = item.LanguageCode };
                    db.AutomationRules.Add(rule);
                }
                rule.AutoReplyEnabled = item.AutoReplyEnabled;
                rule.MinClassificationConfidence = item.MinClassificationConfidence;
                rule.MinMatchScore = item.MinMatchScore;
                rule.Mode = Enum.TryParse<AutomationMode>(item.Mode, true, out var mode) ? mode : AutomationMode.Shadow;
                rule.UpdatedBy = user.Identity?.Name;
                rule.UpdatedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            await settings.IncrementKnowledgeBaseVersionAsync(user.Identity?.Name);
            await audit.WriteAsync(user.Identity?.Name, "AUTOMATION_RULES_UPDATED", "AutomationRule", 0, null, $"{body.Count} rules");
            return Results.Ok(new { saved = body.Count });
        }).RequireAuthorization("AdminOnly");

        app.MapPost("/api/admin/automation/pause", async (ClaimsPrincipal user, SettingsService settings, AuditService audit) =>
        {
            await settings.SetAsync("automation.paused", "true", user.Identity?.Name);
            await audit.WriteAsync(user.Identity?.Name, "AUTOMATION_PAUSED", "Setting", 0, "false", "true");
            return Results.Ok(new { paused = true });
        }).RequireAuthorization("AdminOnly");

        app.MapPost("/api/admin/automation/resume", async (ClaimsPrincipal user, SettingsService settings, AuditService audit) =>
        {
            await settings.SetAsync("automation.paused", "false", user.Identity?.Name);
            await audit.WriteAsync(user.Identity?.Name, "AUTOMATION_RESUMED", "Setting", 0, "true", "false");
            return Results.Ok(new { paused = false });
        }).RequireAuthorization("AdminOnly");

        app.MapPost("/api/admin/automation/mode", async ([FromBody] ModeRequest body, ClaimsPrincipal user, SettingsService settings, AuditService audit) =>
        {
            var allowed = new[] { "Shadow", "HumanApprovedDrafts", "Automatic" };
            if (!allowed.Contains(body.Mode, StringComparer.OrdinalIgnoreCase))
                return ApiError.Result("VALIDATION_FAILED", "Mode must be Shadow, HumanApprovedDrafts or Automatic.", 400);
            await settings.SetAsync("automation.mode", body.Mode, user.Identity?.Name);
            await audit.WriteAsync(user.Identity?.Name, "AUTOMATION_MODE_CHANGED", "Setting", 0, null, body.Mode);
            return Results.Ok(new { mode = body.Mode });
        }).RequireAuthorization("AdminOnly");

        app.MapGet("/api/suppression", async (AppDbContext db, CancellationToken ct) =>
        {
            var items = await db.SenderSuppressions.OrderByDescending(s => s.AddedAt)
                .Select(s => new { s.Id, s.AddressOrDomain, s.Reason, s.AddedBy, s.AddedAt, s.ExpiresAt }).ToListAsync(ct);
            return Results.Ok(new { items });
        }).RequireAuthorization("AnyStaff");

        app.MapPost("/api/suppression", async ([FromBody] SuppressionRequest body, ClaimsPrincipal user, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.AddressOrDomain)) return ApiError.Result("VALIDATION_FAILED", "addressOrDomain is required.", 400);
            var value = body.AddressOrDomain.Trim().ToLowerInvariant();
            if (await db.SenderSuppressions.AnyAsync(s => s.AddressOrDomain == value, ct))
                return ApiError.Result("CONFLICT", "Entry already exists.", 409);
            var entry = new SenderSuppression { AddressOrDomain = value, Reason = body.Reason, AddedBy = user.Identity?.Name ?? "unknown", ExpiresAt = body.ExpiresAt };
            db.SenderSuppressions.Add(entry);
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(user.Identity?.Name, "SUPPRESSION_ADDED", "Suppression", entry.Id, null, value);
            return Results.Created($"/api/suppression/{entry.Id}", new { entry.Id });
        }).RequireAuthorization("OpsWrite");

        app.MapDelete("/api/suppression/{id:long}", async (long id, ClaimsPrincipal user, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var entry = await db.SenderSuppressions.FirstOrDefaultAsync(s => s.Id == id, ct);
            if (entry is null) return ApiError.Result("NOT_FOUND", "Entry not found.", 404);
            db.SenderSuppressions.Remove(entry);
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(user.Identity?.Name, "SUPPRESSION_REMOVED", "Suppression", id, entry.AddressOrDomain, null);
            return Results.Ok(new { deleted = true });
        }).RequireAuthorization("OpsWrite");

        app.MapPost("/api/feedback", async ([FromBody] FeedbackRequest body, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            db.CustomerFeedback.Add(new CustomerFeedback
            {
                CaseId = body.CaseId, ReplyId = body.ReplyId, Helpful = body.Helpful,
                Comment = body.Comment, ReceivedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { saved = true });
        }).RequireAuthorization("AnyStaff");

        app.MapGet("/api/ai/usage", async (AppDbContext db, int days = 30, CancellationToken ct = default) =>
        {
            days = days is 0 ? 30 : Math.Clamp(days, 1, 365);
            var from = DateTime.UtcNow.AddDays(-days);
            var logs = await db.AiProcessingLogs.Where(l => l.CreatedAt >= from).ToListAsync(ct);
            var totalCost = logs.Sum(l => l.EstimatedCost);
            var byDay = logs.GroupBy(l => l.CreatedAt.Date).Select(g => new
            {
                Date = g.Key.ToString("yyyy-MM-dd"), Calls = g.Count(), Tokens = g.Sum(x => x.InputTokens + x.OutputTokens),
                Cost = Math.Round(g.Sum(x => x.EstimatedCost), 4), Errors = g.Count(x => x.Outcome != AiOutcome.Success)
            }).OrderBy(x => x.Date).ToList();
            return Results.Ok(new
            {
                TotalCalls = logs.Count,
                TotalTokens = logs.Sum(l => l.InputTokens + l.OutputTokens),
                TotalCost = Math.Round(totalCost, 4),
                AvgLatencyMs = logs.Count == 0 ? 0 : (int)logs.Average(l => l.LatencyMs),
                Errors = logs.Count(l => l.Outcome != AiOutcome.Success),
                ByDay = byDay,
                ByOutcome = logs.GroupBy(l => l.Outcome.ToString()).Select(g => new { Outcome = g.Key, Count = g.Count() })
            });
        }).RequireAuthorization("AnyStaff");

        app.MapGet("/api/queue/dead-letter", async (AppDbContext db, CancellationToken ct) =>
        {
            var items = await db.Emails.AsNoTracking()
                .Where(e => e.ProcessingStatus == EmailProcessingStatus.Failed || e.ProcessingStatus == EmailProcessingStatus.ManuallyHandled)
                .OrderByDescending(e => e.ReceivedAt).Take(100)
                .Select(e => new { e.Id, e.Subject, e.SenderAddress, Status = e.ProcessingStatus.ToString(), e.Attempts, e.LastError, e.ReceivedAt })
                .ToListAsync(ct);
            return Results.Ok(new { items });
        }).RequireAuthorization("OpsRead");

        app.MapGet("/api/analytics/summary", async (AppDbContext db, CancellationToken ct) =>
        {
            var today = DateTime.UtcNow.Date;
            var emails = db.Emails;
            var todayCount = await emails.CountAsync(e => e.ReceivedAt >= today, ct);
            var autoReplied = await emails.CountAsync(e => e.ProcessingStatus == EmailProcessingStatus.AutoReplied, ct);
            var pendingHuman = await emails.CountAsync(e => e.ProcessingStatus == EmailProcessingStatus.PendingHuman, ct);
            var urgent = await db.HumanEscalations.CountAsync(e => e.Status != EscalationStatus.Resolved && e.Priority == Priority.Urgent, ct);
            var breached = await db.HumanEscalations.CountAsync(e => e.SlaBreachedAt != null, ct);
            var escalatedToday = await db.HumanEscalations.CountAsync(e => e.CreatedAt >= today, ct);
            var total = await emails.CountAsync(e => e.Direction == EmailDirection.In, ct);
            var reopens = await db.Cases.SumAsync(c => c.ReopenCount, ct);
            var answeredCases = await db.Cases.CountAsync(c => c.Status != CaseStatus.New, ct);
            var costValues = await db.AiProcessingLogs.Where(l => l.CreatedAt >= today).Select(l => l.EstimatedCost).ToListAsync(ct);
            var cost = costValues.Sum();
            var byCategory = await emails.Where(e => e.Classification != null)
                .GroupBy(e => e.Classification!.Category!.Name)
                .Select(g => new { Category = g.Key, Count = g.Count() }).OrderByDescending(x => x.Count).ToListAsync(ct);
            var byLanguage = await emails.Where(e => e.Classification != null)
                .GroupBy(e => e.Classification!.Language)
                .Select(g => new { Language = g.Key, Count = g.Count() }).OrderByDescending(x => x.Count).ToListAsync(ct);
            var byStatus = await emails.GroupBy(e => e.ProcessingStatus)
                .Select(g => new { Status = g.Key.ToString(), Count = g.Count() }).ToListAsync(ct);
            var last7Raw = await emails.Where(e => e.ReceivedAt >= today.AddDays(-7))
                .GroupBy(e => e.ReceivedAt.Date).Select(g => new { Date = g.Key, Count = g.Count() })
                .OrderBy(x => x.Date).ToListAsync(ct);
            var last7 = last7Raw.Select(x => new { Date = x.Date.ToString("yyyy-MM-dd"), x.Count }).ToList();

            return Results.Ok(new
            {
                Today = new { Emails = todayCount, AutoReplied = await emails.CountAsync(e => e.ReceivedAt >= today && e.ProcessingStatus == EmailProcessingStatus.AutoReplied, ct), Escalated = escalatedToday, Cost = Math.Round(cost, 4) },
                Totals = new { Emails = total, AutoReplied = autoReplied, PendingHuman = pendingHuman, Urgent = urgent, SlaBreached = breached },
                AutomationRate = total == 0 ? 0 : Math.Round((double)autoReplied / total, 4),
                ReopenRate = answeredCases == 0 ? 0 : Math.Round((double)reopens / answeredCases, 4),
                ByCategory = byCategory, ByLanguage = byLanguage, ByStatus = byStatus, Last7Days = last7
            });
        }).RequireAuthorization("AnyStaff");

        app.MapGet("/api/operations/subscriptions", async (AppDbContext db, CancellationToken ct) =>
        {
            var items = await db.WebhookSubscriptions.OrderByDescending(s => s.Id).Take(10)
                .Select(s => new { s.Id, s.GraphSubscriptionId, s.Resource, s.Status, s.ExpiresAt, s.LastRenewedAt }).ToListAsync(ct);
            return Results.Ok(new { items });
        }).RequireAuthorization("OpsRead");

        app.MapGet("/api/operations/sync-failures", async (AppDbContext db, CancellationToken ct) =>
        {
            var items = await db.OutlookSyncActions.AsNoTracking()
                .Where(a => a.Status == SyncStatus.Failed)
                .OrderByDescending(a => a.UpdatedAt).Take(100)
                .Select(a => new { a.Id, a.EmailId, Action = a.ActionType.ToString(), a.FolderName, a.Attempts, a.LastError, a.UpdatedAt })
                .ToListAsync(ct);
            return Results.Ok(new { items });
        }).RequireAuthorization("OpsRead");

        app.MapGet("/api/settings", async (AppDbContext db, CancellationToken ct) =>
        {
            var items = await db.SystemSettings.OrderBy(s => s.Key)
                .Select(s => new { s.Key, s.Value, s.UpdatedBy, s.UpdatedAt }).ToListAsync(ct);
            return Results.Ok(new { items });
        }).RequireAuthorization("AnyStaff");

        app.MapPut("/api/settings/{key}", async (string key, [FromBody] SettingUpdate body, ClaimsPrincipal user, SettingsService settings, AuditService audit) =>
        {
            if (string.IsNullOrWhiteSpace(key) || body.Value is null) return ApiError.Result("VALIDATION_FAILED", "key and value are required.", 400);
            var previous = await settings.GetAsync(key);
            await settings.SetAsync(key, body.Value, user.Identity?.Name);
            await audit.WriteAsync(user.Identity?.Name, "SETTING_UPDATED", "Setting", 0, previous, body.Value, null, key);
            return Results.Ok(new { key, value = body.Value });
        }).RequireAuthorization("AdminOnly");

        return app;
    }

    public sealed record ModeRequest(string Mode);
    public sealed record SuppressionRequest(string AddressOrDomain, string? Reason, DateTime? ExpiresAt);
    public sealed record FeedbackRequest(long? CaseId, long? ReplyId, bool Helpful, string? Comment);
    public sealed record SettingUpdate(string Value);
}
