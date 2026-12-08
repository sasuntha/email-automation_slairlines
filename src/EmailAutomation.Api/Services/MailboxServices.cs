using System.Text.Json;
using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Services;

public class WebhookNotificationService(AppDbContext db, IOptions<GraphOptions> graph, OutboxService outbox, FileBodyStore bodies)
{
    private string MailboxKey => graph.Value.Mailbox;

    public object ValidationResponse(string[] tokens) => new { validationTokens = tokens };

    public async Task<int> HandleAsync(JsonElement values, CancellationToken ct)
    {
        if (values.ValueKind != JsonValueKind.Array) return 0;
        var created = 0;
        foreach (var value in values.EnumerateArray())
        {
            var clientState = value.TryGetProperty("clientState", out var cs) ? cs.GetString() : null;
            if (!string.Equals(clientState, graph.Value.ClientState, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(graph.Value.ClientState))
                throw new UnauthorizedAccessException("Invalid clientState.");

            var id = value.GetProperty("resourceData").GetProperty("id").GetString();
            if (string.IsNullOrWhiteSpace(id)) continue;
            var conversationId = value.GetProperty("resourceData").TryGetProperty("conversationId", out var cid) ? cid.GetString() : null;

            var exists = await db.Emails.AnyAsync(e => e.MailboxKey == MailboxKey && e.GraphMessageId == id, ct);
            if (exists) continue;

            db.Emails.Add(new Email
            {
                MailboxKey = MailboxKey, GraphMessageId = id, ImmutableId = id,
                ConversationId = conversationId ?? "", SenderAddress = "pending@unknown",
                Subject = "", ReceivedAt = DateTime.UtcNow, ProcessingStatus = EmailProcessingStatus.Received,
                CorrelationId = Guid.NewGuid().ToString("N")
            });
            db.OutboxMessages.Add(new OutboxMessage { Type = "email-received", Payload = JsonSerializer.Serialize(new { graphMessageId = id }) });
            await db.SaveChangesAsync(ct);
            created++;
        }
        return created;
    }
}

public class ReconciliationService(AppDbContext db, IGraphMailboxClient graph, IOptions<GraphOptions> graphOptions,
    SettingsService settings, OutboxService outbox, FileBodyStore bodies, ILogger<ReconciliationService> logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        if (!graph.IsConfigured) return;
        var mailboxKey = graphOptions.Value.Mailbox;
        var deltaLink = await settings.GetAsync("graph.deltaLink");
        string? next = string.IsNullOrWhiteSpace(deltaLink) ? null : deltaLink;
        var pages = 0;
        var seen = 0;

        do
        {
            var page = await graph.DeltaAsync(next, ct);
            foreach (var message in page.Messages)
            {
                if (string.IsNullOrWhiteSpace(message.Id)) continue;
                seen++;
                var exists = await db.Emails.AnyAsync(e => e.MailboxKey == mailboxKey && e.ImmutableId == message.Id, ct);
                if (exists) continue;
                var body = HtmlText.ToPlainText(message.BodyHtml);
                db.Emails.Add(new Email
                {
                    MailboxKey = mailboxKey, GraphMessageId = message.Id, ImmutableId = message.Id,
                    ConversationId = message.ConversationId, InternetMessageId = message.InternetMessageId,
                    InReplyTo = message.InReplyTo, References = message.References,
                    SenderAddress = message.FromAddress, SenderName = message.FromName,
                    Recipients = message.Recipients, Subject = message.Subject,
                    BodyText = body, BodyReference = await bodies.SaveAsync(message.BodyHtml, ct),
                    ReceivedAt = message.ReceivedDateTime, ProcessingStatus = EmailProcessingStatus.Received,
                    HasAttachments = message.HasAttachments, CorrelationId = Guid.NewGuid().ToString("N")
                });
                db.OutboxMessages.Add(new OutboxMessage { Type = "email-received", Payload = JsonSerializer.Serialize(new { graphMessageId = message.Id }) });
            }
            await db.SaveChangesAsync(ct);
            next = page.NextLink;
            if (page.NextLink is not null)
                await settings.SetAsync("graph.deltaLink", page.NextLink, "reconciliation");
            if (page.DeltaLink is not null)
                await settings.SetAsync("graph.deltaLink", page.DeltaLink, "reconciliation");
            pages++;
        } while (next is not null && pages < 10);

        if (seen > 0)
            await settings.SetAsync("graph.lastSeenAt", DateTime.UtcNow.ToString("o"), "reconciliation");
        logger.LogInformation("Reconciliation completed: {Seen} messages across {Pages} pages", seen, pages);
    }
}

public class SubscriptionService(AppDbContext db, IGraphMailboxClient graph, IOptions<GraphOptions> graphOptions)
{
    public async Task RunAsync(CancellationToken ct)
    {
        if (!graph.IsConfigured || string.IsNullOrWhiteSpace(graphOptions.Value.NotificationUrl)) return;

        var existing = await db.WebhookSubscriptions.OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);
        var now = DateTime.UtcNow;
        if (existing is null || existing.ExpiresAt < now.AddHours(6) ||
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
            catch (Exception ex)
            {
                db.WebhookSubscriptions.Add(new WebhookSubscription
                {
                    GraphSubscriptionId = existing?.GraphSubscriptionId,
                    Resource = graphOptions.Value.SubscriptionResource ?? "inbox/messages",
                    ExpiresAt = existing?.ExpiresAt ?? now, Status = "Failed: " + ex.Message, LastRenewedAt = now
                });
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
            catch (Exception ex) { existing.Status = "RenewalFailed: " + ex.Message; }
        }
        await db.SaveChangesAsync(ct);
    }
}

public class DevIngestionService(AppDbContext db, OutboxService outbox, FileBodyStore bodies, IOptions<GraphOptions> graphOptions)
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
