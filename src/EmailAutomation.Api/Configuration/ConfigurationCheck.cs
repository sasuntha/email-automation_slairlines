using EmailAutomation.Data;
using EmailAutomation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EmailAutomation.Configuration;

internal static class ConfigurationCheck
{
    // Run before migrations, seeding and hosted workers. Never print credentials or service response bodies.
    internal static async Task<int> RunAsync(IServiceProvider services)
    {
        var graph = services.GetRequiredService<IOptions<GraphOptions>>().Value;
        var ai = services.GetRequiredService<IOptions<AiOptions>>().Value;
        var failed = false;
        void Fail(string message)
        {
            Console.WriteLine($"FAIL  {message}");
            failed = true;
        }

        try
        {
            var db = services.GetRequiredService<AppDbContext>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            if (!await db.Database.CanConnectAsync(timeout.Token))
                Fail("Cannot connect to the existing database. Check Database__Provider and ConnectionStrings__Default.");
            else if (db.Database.IsSqlServer() && (await db.Database.GetPendingMigrationsAsync(timeout.Token)).Any())
                Fail("SQL Server migrations are pending. Run database setup before connecting Graph.");
            else
            {
                var settings = services.GetRequiredService<SettingsService>();
                var mode = await settings.ModeAsync();
                var paused = await settings.IsPausedAsync();
                Console.WriteLine($"OK    Database connected. Mode = {mode}, paused = {paused}.");
                if (!mode.Equals("Shadow", StringComparison.OrdinalIgnoreCase))
                    Console.WriteLine("WARN  Mailbox changes are enabled. Select Shadow before a trial.");
            }
        }
        catch (Exception ex)
        {
            Fail($"Database check failed ({ex.GetType().Name}). Verify connection, schema and permissions.");
        }

        if (ai.Provider.Equals("Rules", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(ai.ApiKey))
            Fail("Local Rules classifier selected. Configure Ai__Provider and Ai__ApiKey for live classification.");
        else if (!Uri.TryCreate(ai.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps ||
                 endpoint.Host == "your-resource.openai.azure.com" || string.IsNullOrWhiteSpace(ai.Model))
            Fail("Check Ai__Endpoint and Ai__Model.");
        else
            Console.WriteLine("INFO  AI settings present. This check does not call the AI provider.");
        if (string.IsNullOrWhiteSpace(ai.EmbeddingModel))
            Console.WriteLine("WARN  Ai__EmbeddingModel is empty. Automatic FAQ matching is disabled.");

        foreach (var (name, value) in new[] { ("TenantId", graph.TenantId), ("ClientId", graph.ClientId),
                     ("ClientSecret", graph.ClientSecret), ("Mailbox", graph.Mailbox) })
            if (string.IsNullOrWhiteSpace(value)) Fail($"Graph__{name} is missing.");
        if (!graph.HasClientState) Fail("Replace Graph__ClientState with a random secret of up to 128 characters.");
        if (!graph.HasWebhookUrl) Fail("Set Graph__NotificationUrl to the public HTTPS webhook endpoint.");
        if (graph.HasClientState && graph.HasWebhookUrl)
            Console.WriteLine("INFO  Webhook settings present. Public delivery requires a running subscription.");
        if (services.GetRequiredService<IHostEnvironment>().IsDevelopment() &&
            services.GetRequiredService<IConfiguration>().GetValue<bool>("Dev:AllowInbound"))
            Console.WriteLine("WARN  Set Dev__AllowInbound=false when connecting a live mailbox.");

        if (graph.HasCredentials)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var client = services.GetRequiredService<IGraphMailboxClient>();
                await client.InboxIdAsync(timeout.Token);
                Console.WriteLine("OK    Graph authentication and Inbox folder lookup succeeded. Send and move permissions are untested.");
            }
            catch (HttpRequestException ex)
            {
                Fail($"Graph Inbox request failed ({ex.StatusCode?.ToString() ?? "network error"}). Check mailbox and application access.");
            }
            catch (Exception ex)
            {
                Fail($"Graph access failed ({ex.GetType().Name}). Check tenant, client ID, secret value and connectivity.");
            }
        }
        return failed ? 1 : 0;
    }
}
