using EmailAutomation.Configuration;
using System.Text;
using System.Text.Json;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmailAutomation.Services;

public class FileBodyStore
{
    private readonly string _root;
    public FileBodyStore(Microsoft.Extensions.Options.IOptions<StorageOptions> options)
    {
        _root = options.Value.Root;
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(string html, CancellationToken ct)
    {
        var name = $"{DateTime.UtcNow:yyyyMMdd}/{Guid.NewGuid():N}.html";
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, html ?? "", new UTF8Encoding(false), ct);
        return name;
    }

    public async Task<string?> ReadAsync(string? reference, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reference)) return null;
        var path = Path.Combine(_root, reference);
        return File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : null;
    }
}

public class OutboxService(AppDbContext db)
{
    public async Task EnqueueAsync(string type, object payload, CancellationToken ct)
    {
        db.OutboxMessages.Add(new OutboxMessage { Type = type, Payload = JsonSerializer.Serialize(payload) });
        await db.SaveChangesAsync(ct);
    }
}

public class OutlookSyncService(AppDbContext db, IGraphMailboxClient graph, ILogger<OutlookSyncService> logger)
{
    internal const string MissingMessage = "GRAPH_MESSAGE_NOT_FOUND";

    // Check only folder metadata. Never create a folder to decide whether a message can be processed.
    public async Task<bool> IsOutsideInboxAsync(Email email, CancellationToken ct)
    {
        if (email.GraphMessageId.StartsWith("dev-", StringComparison.Ordinal)) return false;
        if (!graph.IsConfigured) throw new GraphNotConfiguredException();
        var missingIsFinal = email.CaseId is not null || email.ProcessingStatus == EmailProcessingStatus.PendingHuman;
        if (email.IgnoreReason == MissingMessage)
        {
            if (missingIsFinal) return true;
            // Recheck uncased mail replayed after an earlier 404.
            email.IgnoreReason = null;
        }
        string? parent;
        try { parent = await graph.GetParentFolderIdAsync(email.GraphMessageId, ct); }
        catch (HttpRequestException ex) when (missingIsFinal && ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            // New mail goes through the processor's bounded retry path instead.
            email.IgnoreReason = MissingMessage;
            return true;
        }
        if (string.IsNullOrWhiteSpace(parent)) throw new InvalidOperationException("MESSAGE_PARENT_FOLDER_UNKNOWN");
        return !string.Equals(parent, await graph.InboxIdAsync(ct), StringComparison.Ordinal);
    }

    public async Task EnqueueFolderMoveAsync(long emailId, string folderPurpose, CancellationToken ct)
    {
        if (await new SettingsService(db).IsShadowAsync()) return;
        StageFolderMove(emailId, folderPurpose);
        await db.SaveChangesAsync(ct);
    }

    internal void StageFolderMove(long emailId, string folderPurpose)
    {
        db.OutlookSyncActions.Add(new OutlookSyncAction { EmailId = emailId, ActionType = SyncActionType.FolderMove, FolderName = folderPurpose });
        db.OutboxMessages.Add(new OutboxMessage { Type = "outlook-sync", Payload = JsonSerializer.Serialize(new { emailId }) });
    }

    public async Task ProcessPendingAsync(int max, CancellationToken ct)
    {
        var settings = new SettingsService(db);
        if (!graph.IsConfigured || await settings.IsShadowAsync()) return;
        var actions = await db.OutlookSyncActions
            .Where(a => a.Status == SyncStatus.Pending || a.Status == SyncStatus.Retrying)
            .OrderBy(a => a.UpdatedAt).Take(max).ToListAsync(ct);
        foreach (var action in actions)
        {
            try
            {
                var email = await db.Emails.FirstAsync(e => e.Id == action.EmailId, ct);
                if (await settings.IsShadowAsync()) return;
                if ((action.FolderName == "HumanInspect" && email.ProcessingStatus == EmailProcessingStatus.ManuallyHandled) ||
                    email.ObservationOnly || email.GraphMessageId.StartsWith("dev-", StringComparison.Ordinal))
                {
                    action.Status = SyncStatus.Skipped;
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                if (await IsOutsideInboxAsync(email, ct))
                {
                    action.Status = SyncStatus.Skipped;
                    action.LastError = "MESSAGE_OUTSIDE_INBOX";
                    action.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                    continue;
                }

                var folder = await db.OutlookFolders.FirstAsync(f => f.Purpose == action.FolderName, ct);
                var destinationFolderId = folder.GraphFolderId ?? await graph.EnsureFolderAsync(folder.FolderName, ct);
                folder.GraphFolderId = destinationFolderId;
                await db.SaveChangesAsync(ct);
                if (await settings.IsShadowAsync()) return;
                if (await IsOutsideInboxAsync(email, ct))
                {
                    action.Status = SyncStatus.Skipped;
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                await graph.MoveAsync(email.GraphMessageId, destinationFolderId, ct);
                action.Status = SyncStatus.Done;
                action.UpdatedAt = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                action.Attempts++;
                action.LastError = ex.Message;
                action.Status = action.Attempts >= 5 ? SyncStatus.Failed : SyncStatus.Retrying;
                action.UpdatedAt = DateTime.UtcNow;
                if (action.Status == SyncStatus.Failed)
                    logger.LogCritical(ex, "Outlook move for email {EmailId} to {FolderName} failed after {Attempts} attempts",
                        action.EmailId, action.FolderName, action.Attempts);
            }
            await db.SaveChangesAsync(ct);
        }
    }
}

public sealed record ReplyRecipients(List<string> To, List<string> Cc, List<string> Bcc)
{
    public static ReplyRecipients? Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return null;
        if (stored.TrimStart().StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(stored);
                var root = doc.RootElement;
                List<string> Get(string name) => root.TryGetProperty(name, out var v) || root.TryGetProperty(char.ToUpperInvariant(name[0]) + name[1..], out v)
                    ? v.EnumerateArray().Where(a => a.ValueKind == JsonValueKind.String).Select(a => a.GetString()!).Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
                    : [];
                var parsed = new ReplyRecipients(Get("to"), Get("cc"), Get("bcc"));
                return parsed.To.Count + parsed.Cc.Count + parsed.Bcc.Count == 0 ? null : parsed;
            }
            catch (JsonException) { return null; }
        }
        // Legacy format stored before structured recipients: treat every address as To.
        var legacy = stored.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(a => a.Length > 0).ToList();
        return legacy.Count == 0 ? null : new ReplyRecipients(legacy, [], []);
    }

    public string ToJson() => JsonSerializer.Serialize(this);
}

public class ResponseOrchestrator(AppDbContext db, IGraphMailboxClient graph, HistoryService history,
    EscalationService escalations, SettingsService settings, OutboxService outbox, OutlookSyncService sync,
    CaseService cases)
{
    public const string Signature = "This is an automated reply from SriLankan Airlines. To reach a team member, reply to this email and quote your reference number.";

    public async Task<OutgoingReply> QueueAutoReplyAsync(Email email, Case case_, FaqQuestion faq, CancellationToken ct)
    {
        var existing = await db.OutgoingReplies.FirstOrDefaultAsync(r => r.EmailId == email.Id && r.ReplyType == ReplyType.Auto, ct);
        if (existing is not null) return existing;

        var body = $"{faq.ApprovedAnswer.Trim()}\n\nReference: {case_.ReferenceNo}\n{Signature}";
        var reply = new OutgoingReply
        {
            CaseId = case_.Id, EmailId = email.Id,
            IdempotencyKey = $"auto-{email.Id}-{faq.FaqId}-{faq.Version}",
            ReplyType = ReplyType.Auto, Body = body, FaqQuestionId = faq.Id, FaqId = faq.FaqId, FaqVersion = faq.Version,
            CreatedBy = "system"
        };
        db.OutgoingReplies.Add(reply);
        email.ProcessingStatus = EmailProcessingStatus.AutoReplyPending;
        email.ProcessingLeaseExpiresAt = null;
        await db.SaveChangesAsync(ct);
        await outbox.EnqueueAsync("send-reply", new { replyId = reply.Id }, ct);
        await history.CaseAsync(case_.Id, email.Id, "AutoReplyQueued", null, EmailProcessingStatus.AutoReplyPending.ToString(),
            "System", null, $"FAQ {faq.FaqId} v{faq.Version}", email.CorrelationId,
            $"Reply {reply.Id} queued", entityType: "Reply", entityId: reply.Id);
        return reply;
    }

    public async Task SendPendingAsync(int max, CancellationToken ct)
    {
        if (await settings.IsShadowAsync())
        {
            var held = await db.OutgoingReplies.Include(r => r.Email)
                .Where(r => r.SendStatus == SendStatus.Pending && r.ReplyType == ReplyType.Auto)
                .OrderBy(r => r.Id).Take(max).ToListAsync(ct);
            foreach (var item in held)
            {
                item.SendStatus = SendStatus.Cancelled;
                item.ErrorMessage = "Switched to Shadow mode before dispatch.";
                if (item.Email is { ProcessingStatus: EmailProcessingStatus.AutoReplyPending } inbound)
                {
                    inbound.ObservationOnly = true;
                    inbound.ProcessingStatus = EmailProcessingStatus.Held;
                }
            }
            await db.SaveChangesAsync(ct);
            return;
        }
        var pending = await db.OutgoingReplies
            .Where(r => r.SendStatus == SendStatus.Pending)
            .OrderBy(r => r.CreatedAt).Take(max).ToListAsync(ct);
        foreach (var reply in pending) await SendOneAsync(reply, ct);

        var unknown = await db.OutgoingReplies
            .Where(r => r.SendStatus == SendStatus.SendUnknown && (r.SendStartedAt ?? r.CreatedAt) < DateTime.UtcNow.AddMinutes(-1))
            .OrderBy(r => r.CreatedAt).Take(max).ToListAsync(ct);
        foreach (var reply in unknown)
        {
            try { await ReconcileAsync(reply, ct); }
            catch (HttpRequestException ex)
            {
                reply.ErrorMessage = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                await db.SaveChangesAsync(ct);
            }
        }
    }

    private async Task SendOneAsync(OutgoingReply reply, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        var claimed = await db.OutgoingReplies
            .Where(r => r.Id == reply.Id && r.SendStatus == SendStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.SendStatus, SendStatus.DraftCreated)
                .SetProperty(r => r.Version, r => r.Version + 1).SetProperty(r => r.SendStartedAt, started), ct);
        if (claimed == 0) return;
        await db.Entry(reply).ReloadAsync(ct);
        if (reply.SendStatus != SendStatus.DraftCreated) return;

        if (reply.ReplyType == ReplyType.Human)
        {
            await CancelPortalReplyAsync(reply, ct);
            return;
        }

        if (!graph.IsConfigured)
        {
            reply.SendStatus = SendStatus.Failed;
            reply.ErrorMessage = "Graph is not configured";
            reply.Attempts++;
            await db.SaveChangesAsync(ct);
            if (reply.ReplyType == ReplyType.Auto)
                await EscalateTechnicalAsync(reply, "GRAPH_NOT_CONFIGURED", ct);
            return;
        }

        var dispatched = false;
        try
        {
            var email = reply.EmailId is null ? null : await db.Emails.FirstAsync(e => e.Id == reply.EmailId, ct);
            var case_ = reply.CaseId is null ? null : await db.Cases.FirstAsync(c => c.Id == reply.CaseId, ct);

            if (email is null || case_ is null || reply.ReplyType != ReplyType.Auto)
                throw new InvalidOperationException("Missing automatic reply context.");
            if (await CancelAutoReplyForHumanHandlingAsync(reply, email, case_, ct)) return;

            if (string.IsNullOrWhiteSpace(reply.DraftMessageId))
            {
                var subject = BuildReplySubject(email.Subject, case_.ReferenceNo);
                var recipients = ReplyRecipients.Parse(reply.Recipients);
                var template = await settings.GetAsync("reply.htmlTemplate");
                var html = RenderHtml(template, reply.Body, case_.ReferenceNo);
                if (!await ValidateSendAsync(reply, email, case_, ct)) return;
                reply.DraftMessageId = await graph.CreateReplyDraftAsync(email.GraphMessageId, subject, html,
                    recipients?.To.ToArray(), recipients?.Cc.ToArray(), recipients?.Bcc.ToArray(), ct);
                await db.SaveChangesAsync(ct);
            }

            var sending = await db.OutgoingReplies
                .Where(r => r.Id == reply.Id && r.SendStatus == SendStatus.DraftCreated)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.SendStatus, SendStatus.Sending), ct);
            if (sending == 0) return;
            await db.Entry(reply).ReloadAsync(ct);
            if (reply.SendStatus != SendStatus.Sending) return;
            if (await CancelAutoReplyForHumanHandlingAsync(reply, email, case_, ct) ||
                !await ValidateSendAsync(reply, email, case_, ct)) return;

            dispatched = true;
            await graph.SendDraftAsync(reply.DraftMessageId, ct);

            reply.SendStatus = SendStatus.Sent;
            reply.GraphSentMessageId = reply.DraftMessageId;
            reply.SentAt = DateTime.UtcNow;
            reply.Attempts++;
            await db.SaveChangesAsync(ct);

            if (email is not null && reply.ReplyType == ReplyType.Auto)
            {
                if (email.ProcessingStatus == EmailProcessingStatus.AutoReplyPending)
                    email.ProcessingStatus = EmailProcessingStatus.AutoReplied;
                await db.SaveChangesAsync(ct);
                if (case_ is not null && (case_.Status is CaseStatus.New or CaseStatus.Reopened))
                    await cases.SetStatusAsync(case_.Id, CaseStatus.Answered, "System", null, "Automated reply sent", ct);
                await sync.EnqueueFolderMoveAsync(email.Id, "Automated", ct);
            }

            await history.CaseAsync(reply.CaseId, reply.EmailId, "ReplySent", null, SendStatus.Sent.ToString(),
                reply.ReplyType == ReplyType.Auto ? "System" : "User", reply.CreatedBy, null, null,
                $"Reply {reply.Id}; type {reply.ReplyType}", entityType: "Reply", entityId: reply.Id);
        }
        catch (Exception ex)
        {
            if (reply.SendStatus is SendStatus.Cancelled or SendStatus.Sent) throw;

            reply.Attempts++;
            reply.ErrorMessage = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            reply.SendStatus = dispatched ? SendStatus.SendUnknown : reply.Attempts >= 3 ? SendStatus.Failed : SendStatus.Pending;
            await db.SaveChangesAsync(ct);

            if (reply.SendStatus == SendStatus.SendUnknown)
                await history.CaseAsync(reply.CaseId, reply.EmailId, "SendUnknown", null, SendStatus.SendUnknown.ToString(),
                    "System", null, ex.Message, null, $"Reply {reply.Id}", entityType: "Reply", entityId: reply.Id);
            if (reply.SendStatus == SendStatus.Failed && reply.ReplyType == ReplyType.Auto)
                await EscalateTechnicalAsync(reply, "SEND_FAILED", ct);
        }
    }

    private async Task<bool> ValidateSendAsync(OutgoingReply reply, Email email, Case case_, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var faq = await db.FaqQuestions.AsNoTracking().SingleOrDefaultAsync(q =>
            q.Id == reply.FaqQuestionId && q.FaqId == reply.FaqId && q.Version == reply.FaqVersion &&
            q.Category.IsActive && q.IsActive && q.ApprovalStatus == ApprovalStatus.Approved &&
            q.EffectiveFrom <= now && (q.EffectiveTo == null || q.EffectiveTo > now), ct);
        var valid = faq is not null && !email.ObservationOnly && !email.HasAttachments &&
            !email.GraphMessageId.StartsWith("dev-", StringComparison.Ordinal) &&
            reply.Body == $"{faq.ApprovedAnswer.Trim()}\n\nReference: {case_.ReferenceNo}\n{Signature}" &&
            await db.Emails.AnyAsync(e => e.Id == email.Id && e.ProcessingStatus == EmailProcessingStatus.AutoReplyPending &&
                e.CaseId == case_.Id && !e.ObservationOnly && !e.HasAttachments, ct) &&
            await db.Cases.AnyAsync(c => c.Id == case_.Id && c.PossibleDuplicateOf == null &&
                (c.Status == CaseStatus.New || c.Status == CaseStatus.Reopened), ct) &&
            await db.EmailClassifications.AnyAsync(c => c.EmailId == email.Id && c.Language == faq.LanguageCode &&
                c.Intent == faq.Intent && c.CategoryId == faq.CategoryId, ct) &&
            await db.AutomationRules.AnyAsync(r => r.CategoryId == faq.CategoryId && r.LanguageCode == faq.LanguageCode &&
                r.AutoReplyEnabled && r.Mode == AutomationMode.Automatic &&
                (r.EffectiveFrom == null || r.EffectiveFrom <= now) && (r.EffectiveTo == null || r.EffectiveTo > now), ct);
        if (valid && await settings.CanSendAsync())
        {
            if (await sync.IsOutsideInboxAsync(email, ct))
            {
                reply.SendStatus = SendStatus.Cancelled;
                reply.ErrorMessage = "OUTSIDE_INBOX";
                email.ProcessingStatus = EmailProcessingStatus.ManuallyHandled;
                await db.SaveChangesAsync(ct);
                return false;
            }
            if (await settings.CanSendAsync()) return true;
        }

        reply.SendStatus = SendStatus.Cancelled;
        reply.ErrorMessage = valid ? "AUTOMATION_DISABLED" : "FAQ_OR_RULE_CHANGED";
        await EscalateTechnicalAsync(reply, reply.ErrorMessage, ct);
        return false;
    }

    private async Task<bool> CancelAutoReplyForHumanHandlingAsync(OutgoingReply reply, Email email, Case? case_, CancellationToken ct)
    {
        if (reply.ReplyType != ReplyType.Auto) return false;

        string? reason = null;
        if (await settings.IsShadowAsync())
        {
            reply.SendStatus = SendStatus.Cancelled;
            reply.ErrorMessage = "Switched to Shadow mode before dispatch.";
            email.ProcessingStatus = EmailProcessingStatus.Held;
            email.ObservationOnly = true;
            await db.SaveChangesAsync(ct);
            return true;
        }
        if (await sync.IsOutsideInboxAsync(email, ct))
            reason = "OUTSIDE_INBOX";
        else if (case_ is not null && await CaseHumanInvolvement.ExistsAsync(db, case_.Id, ct))
            reason = "CASE_WITH_HUMAN";
        if (reason is null) return false;

        var previousStatus = email.ProcessingStatus;
        var nextStatus = reason == "CASE_WITH_HUMAN"
            ? EmailProcessingStatus.PendingHuman
            : EmailProcessingStatus.ManuallyHandled;
        if (StatusRules.CanTransition(previousStatus, nextStatus))
            email.ProcessingStatus = nextStatus;
        if (reason == "OUTSIDE_INBOX")
            email.IgnoreReason ??= reason;
        email.ProcessingLeaseExpiresAt = null;
        email.ProcessingWorkerId = null;
        reply.SendStatus = SendStatus.Cancelled;
        reply.ErrorMessage = $"Automatic reply cancelled: {reason}.";
        await db.SaveChangesAsync(ct);
        if (reason == "CASE_WITH_HUMAN" && case_ is not null)
            await escalations.EscalateAsync(email, case_, reason, "A human is already handling this case.",
                case_.Priority, "System", null, ct);
        else
            await history.CaseAsync(email.CaseId, email.Id, "AutoReplyCancelled", previousStatus.ToString(),
                email.ProcessingStatus.ToString(), "System", null, reason, email.CorrelationId,
                $"Reply {reply.Id} was not sent", entityType: "Reply", entityId: reply.Id);
        return true;
    }

    private async Task ReconcileAsync(OutgoingReply reply, CancellationToken ct)
    {
        // An uncertain POST must never trigger a second send. Match an immutable ID, not just a subject.
        var email = await db.Emails.FirstOrDefaultAsync(e => e.Id == reply.EmailId, ct);
        var case_ = await db.Cases.FirstOrDefaultAsync(c => c.Id == reply.CaseId, ct);
        if (email is null || case_ is null || reply.DraftMessageId is null) return;
        var sent = await graph.FindSentAsync(email.ConversationId, case_.ReferenceNo, email.SenderAddress, ct);
        if (sent?.Id != reply.DraftMessageId) return;
        reply.SendStatus = SendStatus.Sent;
        reply.GraphSentMessageId = sent.Id;
        reply.SentAt = sent.SentDateTime ?? DateTime.UtcNow;
        reply.ErrorMessage = null;
        bool finish = email.ProcessingStatus == EmailProcessingStatus.AutoReplyPending;
        if (finish) email.ProcessingStatus = EmailProcessingStatus.AutoReplied;
        await db.SaveChangesAsync(ct);
        if (finish && (case_.Status is CaseStatus.New or CaseStatus.Reopened) &&
            !await CaseHumanInvolvement.ExistsAsync(db, case_.Id, ct))
        {
            await cases.SetStatusAsync(case_.Id, CaseStatus.Answered, "System", null, "Confirmed in Sent Items", ct);
            await sync.EnqueueFolderMoveAsync(email.Id, "Automated", ct);
        }
        await history.CaseAsync(case_.Id, email.Id, "ReplyReconciled", "SendUnknown", "Sent", "System", null,
            "Confirmed immutable message ID in Sent Items", email.CorrelationId, entityType: "Reply", entityId: reply.Id);
    }

    private async Task CancelPortalReplyAsync(OutgoingReply reply, CancellationToken ct)
    {
        var previousStatus = reply.SendStatus;
        reply.SendStatus = SendStatus.Cancelled;
        reply.ErrorMessage = "Portal replies are disabled. Send customer replies from the monitored Outlook mailbox.";
        await db.SaveChangesAsync(ct);
        await history.CaseAsync(reply.CaseId, reply.EmailId, "PortalReplyCancelled", previousStatus.ToString(),
            SendStatus.Cancelled.ToString(), "System", null, "OUTLOOK_ONLY", null,
            $"Reply {reply.Id} was not sent", entityType: "Reply", entityId: reply.Id);
    }

    private async Task EscalateTechnicalAsync(OutgoingReply reply, string reason, CancellationToken ct)
    {
        var email = reply.EmailId is null ? null : await db.Emails.Include(e => e.Case).FirstOrDefaultAsync(e => e.Id == reply.EmailId, ct);
        if (email?.Case is null) return;
        email.ProcessingStatus = EmailProcessingStatus.PendingHuman;
        await escalations.EscalateAsync(email, email.Case, reason, "Automatic reply could not be sent: " + reason,
            Priority.Normal, "System", null, ct);
    }

    public static string BuildReplySubject(string originalSubject, string? reference)
    {
        var subject = originalSubject;
        if (string.IsNullOrWhiteSpace(subject)) subject = "Your enquiry";
        if (reference is not null && !subject.Contains("[Ref:", StringComparison.OrdinalIgnoreCase))
            subject = $"{subject} [Ref: {reference}]";
        return subject;
    }

    public static string RenderHtml(string? brandTemplate, string text, string? reference)
    {
        var body = ToHtml(text);
        if (string.IsNullOrWhiteSpace(brandTemplate)) return body;
        return brandTemplate
            .Replace("{{body}}", body, StringComparison.OrdinalIgnoreCase)
            .Replace("{{reference}}", System.Net.WebUtility.HtmlEncode(reference ?? ""), StringComparison.OrdinalIgnoreCase);
    }

    public static string ToHtml(string text)
    {
        var escaped = System.Net.WebUtility.HtmlEncode(text).Replace("\r\n", "\n").Replace("\n", "<br/>");
        return $"<html><body><p style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px\">{escaped}</p></body></html>";
    }
}
