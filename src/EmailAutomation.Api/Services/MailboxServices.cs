using System.Text.Json;
using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Services;

public class WebhookNotificationService(AppDbContext db, IOptions<GraphOptions> graph, ILogger<WebhookNotificationService> logger)
{
    private string MailboxKey => graph.Value.Mailbox;
    private static string? Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public async Task<int> HandleAsync(JsonElement values, CancellationToken ct)
    {
        if (values.ValueKind != JsonValueKind.Array) return 0;
        var observe = await new SettingsService(db).IsShadowAsync();
        var created = 0;
        var failed = false;
        var invalid = false;
        foreach (var value in values.EnumerateArray())
        {
            try
            {
                if (string.IsNullOrWhiteSpace(graph.Value.ClientState) || Field(value, "clientState") != graph.Value.ClientState)
                {
                    invalid = true;
                    continue;
                }
                if (value.TryGetProperty("lifecycleEvent", out _))
                {
                    var kind = Field(value, "lifecycleEvent");
                    if (kind is not ("missed" or "subscriptionRemoved" or "reauthorizationRequired")) continue;
                    var id = Field(value, "subscriptionId");
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    db.OutboxMessages.Add(new OutboxMessage
                    {
                        Type = "graph-lifecycle", Payload = JsonSerializer.Serialize(new { kind, id })
                    });
                }
                else
                {
                    if (!value.TryGetProperty("resourceData", out var data)) continue;
                    var id = Field(data, "id");
                    if (string.IsNullOrWhiteSpace(id) || id.Length > 200 ||
                        await db.Emails.AnyAsync(e => e.MailboxKey == MailboxKey && e.GraphMessageId == id, ct)) continue;
                    StageInbound(db, MailboxKey, id, DateTime.UtcNow).ObservationOnly = observe;
                }
                await db.SaveChangesAsync(ct);
                created++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();
                logger.LogWarning(ex, "Failed to handle one Graph notification");
                failed = true;
            }
        }
        if (failed) throw new IOException("Retry failed Graph notifications.");
        if (invalid && created == 0) throw new UnauthorizedAccessException();
        return created;
    }

    internal static Email StageInbound(AppDbContext db, string mailbox, string id, DateTime received)
    {
        var email = new Email
        {
            MailboxKey = mailbox, GraphMessageId = id, ImmutableId = id,
            ConversationId = "", SenderAddress = "pending@unknown", Subject = "", ReceivedAt = received,
            ProcessingStatus = EmailProcessingStatus.Received, CorrelationId = Guid.NewGuid().ToString("N")
        };
        db.Emails.Add(email);
        db.OutboxMessages.Add(new OutboxMessage { Type = "email-received", Payload = JsonSerializer.Serialize(new { graphMessageId = id }) });
        return email;
    }
}

public class ReconciliationService(AppDbContext db, IGraphMailboxClient graph, IOptions<GraphOptions> graphOptions,
    SettingsService settings, ILogger<ReconciliationService> logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        if (!graph.IsConfigured) return;
        await Gate.WaitAsync(ct);
        try
        {
            await SyncAsync(ct);
            await settings.SetAsync("graph.failures", "0");
            await settings.SetAsync("graph.lastSuccess", DateTime.UtcNow.ToString("O"));
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            db.ChangeTracker.Clear();
            int.TryParse(await settings.GetAsync("graph.failures"), out var failures);
            await settings.SetAsync("graph.failures", (++failures).ToString());
            if (failures >= 3) logger.LogCritical("Inbox reconciliation failed {Count} consecutive times", failures);
            throw;
        }
        finally { Gate.Release(); }
    }

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private async Task SyncAsync(CancellationToken ct)
    {
        var mailboxKey = graphOptions.Value.Mailbox;
        var cutoff = await settings.GetAsync("graph.goLiveUtc");
        if (cutoff is null)
        {
            cutoff = DateTime.UtcNow.ToString("O");
            await settings.SetAsync("graph.goLiveUtc", cutoff, "reconciliation");
        }
        var live = DateTimeOffset.Parse(cutoff, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;
        var deltaLink = await settings.GetAsync("graph.inboxDeltaV2");
        string? next = string.IsNullOrWhiteSpace(deltaLink) ? null : deltaLink;
        var observe = await settings.IsShadowAsync();
        var pages = 0;
        var seen = 0;

        do
        {
            GraphDeltaPage page;
            try { page = await graph.DeltaAsync(next, ct); }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Gone && next != null)
            {
                // Graph expired the cursor. Restart from the same go-live boundary with ID deduplication.
                await settings.SetAsync("graph.inboxDeltaV2", "");
                page = await graph.DeltaAsync(null, ct);
            }
            foreach (var message in page.Messages)
            {
                if (string.IsNullOrWhiteSpace(message.Id) || message.ReceivedDateTime < live) continue;
                if (db.Emails.Local.Any(e => e.ImmutableId == message.Id) ||
                    await db.Emails.AnyAsync(e => e.MailboxKey == mailboxKey && e.ImmutableId == message.Id, ct)) continue;
                seen++;
                WebhookNotificationService.StageInbound(db, mailboxKey, message.Id, message.ReceivedDateTime).ObservationOnly = observe;
            }
            await db.SaveChangesAsync(ct);
            next = page.NextLink;
            if (page.NextLink is not null)
                await settings.SetAsync("graph.inboxDeltaV2", page.NextLink, "reconciliation");
            if (page.DeltaLink is not null)
                await settings.SetAsync("graph.inboxDeltaV2", page.DeltaLink, "reconciliation");
            pages++;
        } while (next is not null && pages < 10);

        if (seen > 0)
            await settings.SetAsync("graph.lastSeenAt", DateTime.UtcNow.ToString("o"), "reconciliation");
        logger.LogInformation("Reconciliation completed: {Seen} messages across {Pages} pages", seen, pages);
    }
}

public class SubscriptionService(AppDbContext db, IGraphMailboxClient graph, IOptions<GraphOptions> graphOptions)
{
    public async Task RunAsync(CancellationToken ct, string? kind = null, string? subscriptionId = null)
    {
        if (!graph.IsConfigured || string.IsNullOrWhiteSpace(graphOptions.Value.ClientState) || string.IsNullOrWhiteSpace(graphOptions.Value.NotificationUrl)) return;

        await SubscriptionGate.WaitAsync(ct);
        try { await MaintainAsync(kind, subscriptionId, ct); }
        finally { SubscriptionGate.Release(); }
    }

    private static readonly SemaphoreSlim SubscriptionGate = new(1, 1);

    private async Task MaintainAsync(string? kind, string? subscriptionId, CancellationToken ct)
    {
        var existing = await db.WebhookSubscriptions.OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);
        var now = DateTime.UtcNow;
        if (kind is not null && existing?.GraphSubscriptionId is not null && existing.GraphSubscriptionId != subscriptionId) return;
        if (kind == "subscriptionRemoved" || existing is null || existing.ExpiresAt <= now ||
            string.IsNullOrWhiteSpace(existing.GraphSubscriptionId))
        {
            try
            {
                var (id, expiresAt) = await graph.CreateSubscriptionAsync(ct);
                db.WebhookSubscriptions.Add(new WebhookSubscription
                {
                    GraphSubscriptionId = id, Resource = graphOptions.Value.SubscriptionResource ?? "inbox/messages",
                    ExpiresAt = expiresAt, Status = "Active", LastRenewedAt = now
                });
            }
            catch
            {
                db.WebhookSubscriptions.Add(new WebhookSubscription
                {
                    GraphSubscriptionId = null,
                    Resource = graphOptions.Value.SubscriptionResource ?? "inbox/messages",
                    ExpiresAt = now, Status = "CreationFailed", LastRenewedAt = now
                });
                await db.SaveChangesAsync(ct);
                throw;
            }
        }
        else
        {
            try
            {
                var expiresAt = now.AddHours(Math.Min(graphOptions.Value.SubscriptionLifetimeHours, 72));
                await graph.RenewSubscriptionAsync(existing.GraphSubscriptionId!, expiresAt, ct);
                existing.ExpiresAt = expiresAt;
                existing.LastRenewedAt = now;
                existing.Status = "Active";
            }
            catch { existing.Status = "RenewalFailed"; await db.SaveChangesAsync(ct); throw; }
        }
        await db.SaveChangesAsync(ct);
    }
}

public class DevIngestionService(AppDbContext db, FileBodyStore bodies, IOptions<GraphOptions> graphOptions)
{
    public async Task<Email> IngestAsync(string sender, string subject, string body, string? recipients,
        string? conversationId, string? inReplyTo, string? references, CancellationToken ct)
    {
        var id = "dev-" + Guid.NewGuid().ToString("N");
        var html = ResponseOrchestrator.ToHtml(body);
        var email = new Email
        {
            MailboxKey = graphOptions.Value.Mailbox,
            GraphMessageId = id, ImmutableId = id,
            ConversationId = string.IsNullOrWhiteSpace(conversationId) ? id : conversationId,
            InReplyTo = inReplyTo, References = references,
            SenderAddress = sender, Recipients = recipients ?? "",
            Subject = subject, BodyText = HtmlText.ToPlainText(body),
            BodyReference = await bodies.SaveAsync(html, ct),
            ReceivedAt = DateTime.UtcNow, ProcessingStatus = EmailProcessingStatus.Received,
            CorrelationId = Guid.NewGuid().ToString("N")
        };
        db.Emails.Add(email);
        db.OutboxMessages.Add(new OutboxMessage { Type = "email-received", Payload = JsonSerializer.Serialize(new { graphMessageId = id }) });
        await db.SaveChangesAsync(ct);
        return email;
    }
}
