using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Workers;

public class EmailProcessingWorker(IServiceScopeFactory scopeFactory, IOptions<AutomationOptions> options, ILogger<EmailProcessingWorker> logger) : BackgroundService
{
    private readonly string _workerId = $"{Environment.MachineName}-{Guid.NewGuid().ToString("N")[..8]}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var claimed = new List<long>();
                using (var scope = scopeFactory.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var now = DateTime.UtcNow;
                    var lease = now.AddMinutes(options.Value.LeaseMinutes);
                    var ids = await db.Emails
                        .Where(e => e.ProcessingStatus == EmailProcessingStatus.Queued ||
                                    (e.ProcessingStatus == EmailProcessingStatus.Processing && e.ProcessingLeaseExpiresAt < now))
                        .OrderBy(e => e.ReceivedAt).Take(5).Select(e => e.Id).ToListAsync(stoppingToken);

                    foreach (var id in ids)
                    {
                        var affected = await db.Emails
                            .Where(e => e.Id == id && (e.ProcessingStatus == EmailProcessingStatus.Queued ||
                                                       (e.ProcessingStatus == EmailProcessingStatus.Processing && e.ProcessingLeaseExpiresAt < now)))
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(e => e.ProcessingStatus, EmailProcessingStatus.Processing)
                                .SetProperty(e => e.ProcessingLeaseExpiresAt, lease)
                                .SetProperty(e => e.ProcessingWorkerId, _workerId)
                                .SetProperty(e => e.ProcessingFence, e => e.ProcessingFence + 1), stoppingToken);
                        if (affected == 1) claimed.Add(id);
                    }
                }

                foreach (var emailId in claimed)
                {
                    try
                    {
                        using var scope = scopeFactory.CreateScope();
                        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                        var email = await db.Emails.Include(e => e.Classification).FirstAsync(e => e.Id == emailId, stoppingToken);
                        var processor = scope.ServiceProvider.GetRequiredService<EmailProcessor>();
                        await processor.ProcessAsync(email, _workerId, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Unhandled error processing email {EmailId}", emailId);
                    }
                }

                await Task.Delay(claimed.Count == 0 ? 2000 : 250, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Email processing worker iteration failed");
                await Task.Delay(5000, stoppingToken);
            }
        }
    }
}

public class OutboxPublisherWorker(IServiceScopeFactory scopeFactory, ILogger<OutboxPublisherWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var rows = await db.OutboxMessages.Where(o => o.PublishedAt == null).OrderBy(o => o.Id).Take(50).ToListAsync(stoppingToken);
                foreach (var row in rows)
                {
                    try
                    {
                        if (row.Type == "email-received")
                        {
                            using var doc = System.Text.Json.JsonDocument.Parse(row.Payload);
                            var graphId = doc.RootElement.GetProperty("graphMessageId").GetString();
                            await db.Emails.Where(e => e.GraphMessageId == graphId && e.ProcessingStatus == EmailProcessingStatus.Received)
                                .ExecuteUpdateAsync(s => s.SetProperty(e => e.ProcessingStatus, EmailProcessingStatus.Queued), stoppingToken);
                        }
                        else if (row.Type == "graph-lifecycle")
                        {
                            using var job = scopeFactory.CreateScope();
                            using var doc = System.Text.Json.JsonDocument.Parse(row.Payload);
                            var kind = doc.RootElement.GetProperty("kind").GetString();
                            if (kind != "missed")
                                await job.ServiceProvider.GetRequiredService<SubscriptionService>().RunAsync(stoppingToken,
                                    kind, doc.RootElement.GetProperty("id").GetString());
                            if (kind is "missed" or "subscriptionRemoved")
                                await job.ServiceProvider.GetRequiredService<ReconciliationService>().RunAsync(stoppingToken);
                        }
                        row.PublishedAt = DateTime.UtcNow;
                    }
                    catch (Exception ex)
                    {
                        row.Attempts++;
                        row.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                        if (row.Attempts >= 10)
                        {
                            logger.LogCritical(ex, "Outbox job {Id} ({Type}) exhausted retries", row.Id, row.Type);
                            row.PublishedAt = DateTime.UtcNow;
                        }
                    }
                }
                await db.SaveChangesAsync(stoppingToken);
                await Task.Delay(1000, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox publisher iteration failed");
                await Task.Delay(5000, stoppingToken);
            }
        }
    }
}

public class ReplySendingWorker(IServiceScopeFactory scopeFactory, ILogger<ReplySendingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var responses = scope.ServiceProvider.GetRequiredService<ResponseOrchestrator>();
                var sync = scope.ServiceProvider.GetRequiredService<OutlookSyncService>();
                await responses.SendPendingAsync(10, stoppingToken);
                await sync.ProcessPendingAsync(10, stoppingToken);
                await Task.Delay(3000, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Reply sending worker iteration failed");
                await Task.Delay(5000, stoppingToken);
            }
        }
    }
}

public class RecoverySweepWorker(IServiceScopeFactory scopeFactory, ILogger<RecoverySweepWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = DateTime.UtcNow;
                var requeued = await db.Emails
                    .Where(e => e.ProcessingStatus == EmailProcessingStatus.Processing && e.ProcessingLeaseExpiresAt < now)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(e => e.ProcessingStatus, EmailProcessingStatus.Queued)
                        .SetProperty(e => e.ProcessingLeaseExpiresAt, (DateTime?)null)
                        .SetProperty(e => e.ProcessingWorkerId, (string?)null), stoppingToken);
                await scope.ServiceProvider.GetRequiredService<MailboxOperations>().RunAsync(stoppingToken);
                if (requeued > 0) logger.LogWarning("Requeued {Count} emails with expired processing leases", requeued);
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Recovery sweep failed");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }
}

public class EscalationSlaWorker(IServiceScopeFactory scopeFactory, ILogger<EscalationSlaWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var escalations = scope.ServiceProvider.GetRequiredService<EscalationService>();
                await escalations.MarkBreachesAsync(stoppingToken);
                await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "SLA sweep failed");
                await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
            }
        }
    }
}

public class ReconciliationWorker(IServiceScopeFactory scopeFactory, ILogger<ReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var reconciliation = scope.ServiceProvider.GetRequiredService<ReconciliationService>();
                await reconciliation.RunAsync(stoppingToken);
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Reconciliation failed");
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
        }
    }
}

public class SentReplyReconciliationWorker(IServiceScopeFactory scopeFactory, ILogger<SentReplyReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var sync = scope.ServiceProvider.GetRequiredService<SentReplyReconciliationService>();
                await sync.RunAsync(stoppingToken);
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sent Items reply reconciliation failed");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }
}

public class SubscriptionRenewalWorker(IServiceScopeFactory scopeFactory, ILogger<SubscriptionRenewalWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var subscriptions = scope.ServiceProvider.GetRequiredService<SubscriptionService>();
                await subscriptions.RunAsync(stoppingToken);
                await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Subscription renewal failed");
                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
        }
    }
}
