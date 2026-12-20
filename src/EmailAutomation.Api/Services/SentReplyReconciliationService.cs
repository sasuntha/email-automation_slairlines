using System.Security.Cryptography;
using System.Text;
using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Services;

public class SentReplyReconciliationService(
    AppDbContext db,
    IGraphMailboxClient graph,
    IOptions<GraphOptions> graphOptions,
    SettingsService settings,
    HistoryService history,
    ILogger<SentReplyReconciliationService> logger)
{
    private const string ScanSetting = "graph.sentReplyScanAt";
    private static readonly TimeSpan InitialLookback = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ScanOverlap = TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken ct)
    {
        if (!graph.IsConfigured) return;

        var scanStartedAt = DateTime.UtcNow;
        var savedScanAt = await settings.GetAsync(ScanSetting);
        var since = DateTime.TryParse(savedScanAt, out var previousScan)
            ? previousScan.ToUniversalTime().Subtract(ScanOverlap)
            : scanStartedAt.Subtract(InitialLookback);
        string? nextLink = null;
        var pages = 0;
        var synced = 0;

        do
        {
            var page = await graph.SentItemsAsync(since, nextLink, ct);
            foreach (var message in page.Messages)
            {
                if (await SyncReplyAsync(message, ct)) synced++;
            }
            nextLink = page.NextLink;
            pages++;
        } while (nextLink is not null);

        await settings.SetAsync(ScanSetting, scanStartedAt.ToString("O"), "sent-reply-sync");
        if (synced > 0)
            logger.LogInformation("Synced {Count} Outlook replies across {Pages} Sent Items pages", synced, pages);
    }

    private async Task<bool> SyncReplyAsync(GraphMessage message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(message.Id) ||
            !message.FromAddress.Equals(graphOptions.Value.Mailbox, StringComparison.OrdinalIgnoreCase))
            return false;

        if (await db.OutgoingReplies.AnyAsync(r => r.GraphSentMessageId == message.Id || r.DraftMessageId == message.Id, ct))
            return false;

        var mapped = await db.EmailThreads.Where(t => t.ConversationId == message.ConversationId)
            .Select(t => (long?)t.CaseId).SingleOrDefaultAsync(ct);
        var candidates = await db.Cases
            .Where(c => mapped == null || c.Id == mapped)
            .Include(c => c.Emails)
            .Include(c => c.Participants)
            .Include(c => c.Escalations)
            .Include(c => c.Assignments).AsSplitQuery()
            .Where(c => c.Status == CaseStatus.PendingHuman || c.Status == CaseStatus.InProgress)
            .Where(c => c.Emails.Any(e => e.Direction == EmailDirection.In && e.ConversationId == message.ConversationId))
            .Where(c => c.Escalations.Any(e => e.Status != EscalationStatus.Resolved))
            .ToListAsync(ct);
        var case_ = candidates.FirstOrDefault(c => IsHumanReplyForCase(c, message, graphOptions.Value.Mailbox));
        if (case_ is null) return false;

        var inbound = case_.Emails
            .Where(e => e.Direction == EmailDirection.In && e.ConversationId == message.ConversationId)
            .OrderByDescending(e => e.ReceivedAt)
            .First();
        var sentAt = message.SentDateTime ?? message.ReceivedDateTime;
        var reply = new OutgoingReply
        {
            CaseId = case_.Id,
            EmailId = inbound.Id,
            IdempotencyKey = IdempotencyKey(message.Id),
            ReplyType = ReplyType.Human,
            Body = HtmlText.ToPlainText(message.BodyHtml),
            GraphSentMessageId = message.Id,
            SendStatus = SendStatus.Sent,
            Attempts = 1,
            Recipients = message.Recipients,
            SentAt = sentAt,
            CreatedBy = "Outlook"
        };
        db.OutgoingReplies.Add(reply);

        foreach (var item in case_.Emails.Where(e => e.ProcessingStatus == EmailProcessingStatus.PendingHuman &&
                     e.ConversationId == message.ConversationId && e.ReceivedAt <= sentAt))
            item.ProcessingStatus = EmailProcessingStatus.ManuallyHandled;
        var previousStatus = case_.Status;
        case_.Status = CaseStatus.AwaitingCustomer;
        foreach (var escalation in case_.Escalations.Where(e => e.Status != EscalationStatus.Resolved))
        {
            escalation.Status = EscalationStatus.Resolved;
            escalation.ResolvedAt = sentAt;
            escalation.ResolvedBy = "Outlook";
            escalation.ResolutionReason = "Replied via Outlook";
        }
        foreach (var assignment in case_.Assignments.Where(a => a.UnassignedAt is null))
        {
            assignment.UnassignedAt = sentAt;
            assignment.ChangeReason = "Replied via Outlook";
        }

        await db.SaveChangesAsync(ct);
        await history.CaseAsync(case_.Id, inbound.Id, "OutlookReplySynced", previousStatus.ToString(),
            CaseStatus.AwaitingCustomer.ToString(), "Outlook", message.FromAddress,
            "Agent reply sent from Outlook", inbound.CorrelationId, $"Reply {reply.Id}",
            entityType: "Reply", entityId: reply.Id);
        return true;
    }

    public static bool IsHumanReplyForCase(Case case_, GraphMessage message, string mailbox)
    {
        if (case_.Status is not (CaseStatus.PendingHuman or CaseStatus.InProgress) ||
            !case_.Escalations.Any(e => e.Status != EscalationStatus.Resolved) ||
            !message.FromAddress.Equals(mailbox, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(message.ConversationId) ||
            !case_.Emails.Any(e => e.Direction == EmailDirection.In && e.ConversationId == message.ConversationId))
            return false;

        var authorised = case_.Participants
            .Where(p => p.AuthorisationStatus == AuthorisationStatus.Authorised)
            .Select(p => p.EmailAddress);
        var recipients = CaseService.SplitAddresses(message.Recipients).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return authorised.Any(recipients.Contains);
    }

    private static string IdempotencyKey(string graphMessageId)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(graphMessageId))).ToLowerInvariant();
        return "outlook-" + hash[..56];
    }
}
