using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Services;

public class MailboxOperations(AppDbContext db, IGraphMailboxClient graph, IOptions<GraphOptions> options,
    SettingsService settings, EscalationService escalations, OutlookSyncService sync, ILogger<MailboxOperations> logger,
    IOptions<AutomationOptions> automation)
{
    public async Task RunAsync(CancellationToken ct)
    {
        if (await settings.IsShadowAsync())
        {
            if (automation.Value.AdminAlertsInShadow && graph.IsConfigured)
                await ReportAsync(DateTime.UtcNow, ct, alertsOnly: true);
            return;
        }
        var now = DateTime.UtcNow;
        await RecoverRepliesAsync(now.AddMinutes(-15), ct);
        if (!graph.IsConfigured) return;
        await RepairFoldersAsync(now.AddMinutes(-15), ct);
        await ReportAsync(now, ct);
    }

    private async Task RecoverRepliesAsync(DateTime cutoff, CancellationToken ct)
    {
        var stale = await db.OutgoingReplies.Include(r => r.Email).Include(r => r.Case)
            .Where(r => (r.SendStatus == SendStatus.DraftCreated || r.SendStatus == SendStatus.Sending ||
                         r.SendStatus == SendStatus.SendUnknown) && (r.SendStartedAt ?? r.CreatedAt) < cutoff)
            .OrderBy(r => r.Id).Take(25).ToListAsync(ct);
        foreach (var reply in stale)
        {
            if (await settings.IsShadowAsync()) return;
            var previous = reply.SendStatus;
            var uncertain = previous != SendStatus.DraftCreated;
            var reason = uncertain ? "VERIFY_SENT_ITEMS" : "STALLED_DRAFT";
            reply.SendStatus = SendStatus.Cancelled;
            reply.Version++;
            reply.ErrorMessage = $"Stopped after {previous}. Verify Sent Items and unsent drafts before replying.";
            if (reply.Email is not null && reply.Case is not null)
                await escalations.EscalateAsync(reply.Email, reply.Case, reason, reply.ErrorMessage,
                    Priority.High, "System", null, ct);
            else await db.SaveChangesAsync(ct);
            logger.LogWarning("Reply {Id} stalled in {State}. Check Outlook manually.", reply.Id, previous);
        }
    }

    private async Task RepairFoldersAsync(DateTime cutoff, CancellationToken ct)
    {
        var pending = await db.Emails.Where(e => !e.ObservationOnly && !e.GraphMessageId.StartsWith("dev-") &&
            e.ProcessingStatus == EmailProcessingStatus.PendingHuman && e.IgnoreReason != OutlookSyncService.MissingMessage &&
            (e.FolderCheckedAt == null || e.FolderCheckedAt < cutoff) &&
            !db.OutlookSyncActions.Any(a => a.EmailId == e.Id && a.FolderName == "HumanInspect" &&
                (a.Status == SyncStatus.Pending || a.Status == SyncStatus.Retrying)))
            .OrderBy(e => e.FolderCheckedAt).ThenBy(e => e.Id).Take(20).ToListAsync(ct);
        foreach (var email in pending)
        {
            if (await settings.IsShadowAsync()) return;
            email.FolderCheckedAt = DateTime.UtcNow;
            try
            {
                if (!await sync.IsOutsideInboxAsync(email, ct))
                    await sync.EnqueueFolderMoveAsync(email.Id, "HumanInspect", ct);
                else if (email.IgnoreReason == OutlookSyncService.MissingMessage)
                    logger.LogWarning("Outlook message for email {Id} is missing. Human review remains open.", email.Id);
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "Unable to check Outlook folder for email {Id}", email.Id);
            }
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task ReportAsync(DateTime now, CancellationToken ct, bool alertsOnly = false)
    {
        var address = options.Value.AdminAddress;
        if (string.IsNullOrWhiteSpace(address) || address.Equals(options.Value.Mailbox, StringComparison.OrdinalIgnoreCase)) return;
        var last = DateTimeOffset.TryParse(await settings.GetAsync("operations.digestAt"), out var sent)
            ? sent.UtcDateTime : now.AddDays(-1);
        int.TryParse(await settings.GetAsync("graph.failures"), out var failures);
        var alert = failures >= 3 && await settings.GetAsync("operations.alerted") != "true";
        if (failures < 3 && await settings.GetAsync("operations.alerted") == "true")
            await settings.SetAsync("operations.alerted", "false");
        if (alertsOnly)
        {
            if (!alert || !await settings.IsShadowAsync()) return;
            await graph.SendDigestAsync($"Shadow mode: inbox synchronization failed {failures} consecutive times. Check the administrator portal.", ct);
            await settings.SetAsync("operations.alerted", "true");
            return;
        }
        if (!alert && last > now.AddDays(-1)) return;
        var ignored = await db.Emails.Where(e => e.ProcessingStatus == EmailProcessingStatus.Ignored &&
            !e.ObservationOnly && e.ReceivedAt >= last).GroupBy(e => e.IgnoreReason)
            .Select(g => new { Reason = g.Key, Count = g.Count() }).ToListAsync(ct);
        var open = db.HumanEscalations.Where(e => e.Status != EscalationStatus.Resolved);
        var message = $"""
            Email automation report through {now:u}
            Consecutive inbox sync failures: {failures}
            Last successful inbox sync: {await settings.GetAsync("graph.lastSuccess") ?? "unknown"}
            Open escalations: {await open.CountAsync(ct)}
            Pending reviews with missing Outlook messages: {await db.Emails.CountAsync(e => e.ProcessingStatus == EmailProcessingStatus.PendingHuman && e.IgnoreReason == OutlookSyncService.MissingMessage, ct)}
            Urgent: {await open.CountAsync(e => e.Priority == Priority.Urgent, ct)}
            Verify Sent Items or Drafts: {await open.CountAsync(e => e.ReasonCode == "VERIFY_SENT_ITEMS" || e.ReasonCode == "STALLED_DRAFT", ct)}
            Failed folder actions since {last:u}: {await db.OutlookSyncActions.CountAsync(a => a.UpdatedAt >= last && a.Status == SyncStatus.Failed, ct)}
            Review ignored mail since {last:u}: {ignored.Sum(g => g.Count)}
            {string.Join(", ", ignored.Select(g => $"{g.Reason}: {g.Count}"))}
            """;
        if (await settings.IsShadowAsync()) return;
        await graph.SendDigestAsync(message, ct);
        await settings.SetAsync("operations.digestAt", now.ToString("O"));
        if (alert) await settings.SetAsync("operations.alerted", "true");
    }
}
