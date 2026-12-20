using EmailAutomation.Endpoints;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Services;
using EmailAutomation.Workers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// Load the repository .env so Outlook and AI keys can stay out of source control.
LoadEnv(Directory.GetCurrentDirectory());

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<GraphOptions>().Bind(builder.Configuration.GetSection(GraphOptions.SectionName)).ValidateDataAnnotations();
builder.Services.AddOptions<AiOptions>().Bind(builder.Configuration.GetSection(AiOptions.SectionName));
builder.Services.AddOptions<StorageOptions>().Bind(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.AddOptions<AuthOptions>().Bind(builder.Configuration.GetSection(AuthOptions.SectionName));
builder.Services.AddOptions<AutomationOptions>().Bind(builder.Configuration.GetSection(AutomationOptions.SectionName));

var provider = builder.Configuration["Database:Provider"] ?? "SqlServer";
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? builder.Configuration["SQLSERVER_CONNECTION_STRING"]
    ?? "Server=(localdb)\\MSSQLLocalDB;Database=EmailAutomation;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        options.UseSqlite(connectionString ?? "Data Source=email-automation.db");
    else
        options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure());
});

builder.Services.AddHttpClient<IGraphMailboxClient, GraphMailboxClient>(client => client.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<IClassificationProvider>(sp =>
{
    var options = sp.GetRequiredService<IOptions<AiOptions>>().Value;
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("ai");
    return options.Provider.Equals("Rules", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(options.ApiKey)
        ? new RulesClassificationProvider()
        : options.Provider.Equals("Gemini", StringComparison.OrdinalIgnoreCase)
            ? new GeminiClassificationProvider(http, sp.GetRequiredService<IOptions<AiOptions>>())
            : new OpenAiClassificationProvider(http, sp.GetRequiredService<IOptions<AiOptions>>());
});
builder.Services.AddHttpClient("ai", client => client.Timeout = TimeSpan.FromSeconds(120));
builder.Services.AddScoped<IEmbeddingProvider>(sp =>
{
    var options = sp.GetRequiredService<IOptions<AiOptions>>().Value;
    if (options.Provider.Equals("Rules", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(options.ApiKey)
        || string.IsNullOrWhiteSpace(options.EmbeddingModel))
        return new NullEmbeddingProvider();
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("ai");
    return options.Provider.Equals("Gemini", StringComparison.OrdinalIgnoreCase)
        ? new GeminiEmbeddingProvider(http, sp.GetRequiredService<IOptions<AiOptions>>())
        : new OpenAiEmbeddingProvider(http, sp.GetRequiredService<IOptions<AiOptions>>());
});
builder.Services.AddScoped<EmbeddingService>();

builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<HistoryService>();
builder.Services.AddScoped<ReferenceNumberGenerator>();
builder.Services.AddScoped<SuppressionService>();
builder.Services.AddScoped<CaseService>();
builder.Services.AddScoped<FaqMatchingService>();
builder.Services.AddScoped<DecisionEngine>();
builder.Services.AddScoped<EscalationService>();
builder.Services.AddScoped<AiServiceLayer>();
builder.Services.AddScoped<FileBodyStore>();
builder.Services.AddScoped<OutboxService>();
builder.Services.AddScoped<OutlookSyncService>();
builder.Services.AddScoped<MailboxOperations>();
builder.Services.AddScoped<ResponseOrchestrator>();
builder.Services.AddScoped<EmailProcessor>();
builder.Services.AddScoped<WebhookNotificationService>();
builder.Services.AddScoped<ReconciliationService>();
builder.Services.AddScoped<SentReplyReconciliationService>();
builder.Services.AddScoped<SubscriptionService>();
builder.Services.AddScoped<DevIngestionService>();
builder.Services.AddHostedService<EmailProcessingWorker>();
builder.Services.AddHostedService<OutboxPublisherWorker>();
builder.Services.AddHostedService<ReplySendingWorker>();
builder.Services.AddHostedService<RecoverySweepWorker>();
builder.Services.AddHostedService<EscalationSlaWorker>();
builder.Services.AddHostedService<ReconciliationWorker>();
builder.Services.AddHostedService<SentReplyReconciliationWorker>();
builder.Services.AddHostedService<SubscriptionRenewalWorker>();

var auth = builder.Configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>() ?? new AuthOptions();
var configuredRoles = (auth.ValidRoles ?? Array.Empty<string>()).DefaultIfEmpty("Administrator").ToArray();
if (!builder.Environment.IsDevelopment())
{
    if (!auth.Mode.Equals("EntraId", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Production requires Auth:Mode=EntraId.");
    if (string.IsNullOrWhiteSpace(auth.TenantId) || string.IsNullOrWhiteSpace(auth.Audience))
        throw new InvalidOperationException("Production requires Auth:TenantId and Auth:Audience.");
    if (configuredRoles.Length != 1 || !configuredRoles[0].Equals("Administrator", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Production requires Auth:ValidRoles to contain only Administrator.");
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = auth.Mode.Equals("EntraId", StringComparison.OrdinalIgnoreCase) ? JwtBearerDefaults.AuthenticationScheme : "Dev";
    options.DefaultChallengeScheme = options.DefaultScheme;
})
.AddScheme<DevAuthOptions, DevAuthHandler>("Dev", _ => { });
if (auth.Mode.Equals("EntraId", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddAuthentication().AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.Authority = $"https://login.microsoftonline.com/{auth.TenantId}/v2.0";
        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidIssuer = $"https://login.microsoftonline.com/{auth.TenantId}/v2.0",
            ValidAudience = auth.Audience,
            ValidateAudience = true,
            ValidateIssuer = true,
            RoleClaimType = "roles",
            NameClaimType = "preferred_username"
        };
    });
}

builder.Services.AddAuthorization(options =>
{
    var admin = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireRole("Administrator").Build();
    options.FallbackPolicy = admin;
    foreach (var name in new[] { "AnyStaff", "CaseWrite", "KbWrite", "KbApprove", "OpsWrite", "OpsRead", "AdminOnly" })
        options.AddPolicy(name, admin);
});

builder.Services.AddCors(options => options.AddPolicy("portal", policy => policy
    .WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
    .AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = null);

var app = builder.Build();

app.UseCors("portal");
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        await db.Database.EnsureCreatedAsync();
    else
        await db.Database.MigrateAsync();
    await DbInitializer.SeedAsync(db);
}

app.MapGet("/api/admin/session", (ClaimsPrincipal user) => Results.Ok(new
{
    name = user.Identity?.Name, role = "Administrator"
})).RequireAuthorization("AdminOnly");

app.MapGet("/api/health", async (AppDbContext db, IOptions<GraphOptions> graph, IOptions<AiOptions> ai, IOptions<AuthOptions> authOptions) =>
{
    if (!await db.Database.CanConnectAsync())
        return Results.Json(new { status = "degraded", database = "down" }, statusCode: 503);
    var queued = await db.Emails.CountAsync(e => e.ProcessingStatus == EmailAutomation.Domain.EmailProcessingStatus.Queued);
    var processing = await db.Emails.CountAsync(e => e.ProcessingStatus == EmailAutomation.Domain.EmailProcessingStatus.Processing);
    var pendingReplies = await db.OutgoingReplies.CountAsync(r => r.SendStatus == EmailAutomation.Domain.SendStatus.Pending);
    var subscription = await db.WebhookSubscriptions.OrderByDescending(s => s.Id).FirstOrDefaultAsync();
    var credentials = new[] { graph.Value.TenantId, graph.Value.ClientId, graph.Value.ClientSecret, graph.Value.Mailbox }
        .All(s => !string.IsNullOrWhiteSpace(s));
    var webhookConfigured = Uri.TryCreate(graph.Value.NotificationUrl, UriKind.Absolute, out var url) &&
        url.Scheme == Uri.UriSchemeHttps && !string.IsNullOrWhiteSpace(graph.Value.ClientState);
    var lastDeltaSuccess = await db.SystemSettings.Where(s => s.Key == "graph.lastSuccess").Select(s => s.Value).FirstOrDefaultAsync();
    int.TryParse(await db.SystemSettings.Where(s => s.Key == "graph.failures").Select(s => s.Value).FirstOrDefaultAsync(), out var deltaFailures);
    var outlookReady = credentials && webhookConfigured && subscription?.Status == "Active" &&
        subscription.ExpiresAt > DateTime.UtcNow && deltaFailures < 3 &&
        DateTimeOffset.TryParse(lastDeltaSuccess, out var last) && last > DateTimeOffset.UtcNow.AddMinutes(-15);
    return Results.Ok(new
    {
        status = outlookReady ? "ok" : "degraded",
        database = "up",
        graphConfigured = credentials, outlookReady, webhookConfigured, lastDeltaSuccess, deltaFailures,
        aiProvider = string.IsNullOrWhiteSpace(ai.Value.ApiKey) ? "Rules" : ai.Value.Provider,
        authMode = authOptions.Value.Mode,
        queue = new { queued, processing, pendingReplies },
        subscription = subscription is null ? null : new { subscription.Status, subscription.ExpiresAt }
    });
}).AllowAnonymous();

app.MapPost("/api/webhooks/microsoft-graph", async (HttpRequest request, WebhookNotificationService handler, ILogger<Program> logger) =>
{
    try
    {
        if (request.Query.TryGetValue("validationToken", out var token))
            return Results.Text(token.ToString(), "text/plain");
        using var doc = await JsonDocument.ParseAsync(request.Body);
        var root = doc.RootElement;
        if (root.TryGetProperty("value", out var values))
        {
            await handler.HandleAsync(values, request.HttpContext.RequestAborted);
            return Results.Accepted(null, new { accepted = true });
        }
        return Results.BadRequest(new { error = new { code = "VALIDATION_FAILED", message = "Unknown notification payload." } });
    }
    catch (UnauthorizedAccessException)
    {
        return Results.Json(new { error = new { code = "UNAUTHORIZED", message = "Invalid clientState." } }, statusCode: 401);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Webhook failed; returning 500 so Microsoft Graph retries");
        return Results.Json(new { error = new { code = "DEPENDENCY_UNAVAILABLE", message = "Retry later." } }, statusCode: 500);
    }
}).AllowAnonymous();

app.MapPost("/api/dev/inbound", async (DevInboundRequest body, DevIngestionService ingestion, IOptions<GraphOptions> graph, IConfiguration config, HttpContext http) =>
{
    if (!app.Environment.IsDevelopment()) return Results.NotFound();
    if (graph.Value is { TenantId: not "", Mailbox: not "" } && !config.GetValue<bool>("Dev:AllowInbound"))
        return Results.NotFound();
    if (string.IsNullOrWhiteSpace(body.Sender) || !body.Sender.Contains('@'))
        return Results.BadRequest(new { error = new { code = "VALIDATION_FAILED", message = "A valid sender address is required." } });
    var email = await ingestion.IngestAsync(body.Sender, body.Subject ?? "", body.Body ?? "", body.Recipients,
        body.ConversationId, body.InReplyTo, body.References, http.RequestAborted);
    return Results.Accepted(null, new { emailId = email.Id, status = email.ProcessingStatus.ToString() });
}).AllowAnonymous();

app.MapCasesEndpoints();
app.MapEmailEndpoints();
app.MapEscalationEndpoints();
app.MapKnowledgeEndpoints();
app.MapOperationsEndpoints();

app.Run();

static void LoadEnv(string contentRoot)
{
    var directory = new DirectoryInfo(contentRoot);
    for (var i = 0; i < 5 && directory is not null; i++, directory = directory.Parent)
    {
        var envPath = Path.Combine(directory.FullName, ".env");
        if (File.Exists(envPath))
        {
            DotNetEnv.Env.Load(envPath, new DotNetEnv.LoadOptions(true));
            return;
        }
    }
}

public sealed class DevAuthOptions : AuthenticationSchemeOptions { }

public sealed class DevAuthHandler(IOptionsMonitor<DevAuthOptions> options, ILoggerFactory logger, System.Text.Encodings.Web.UrlEncoder encoder)
    : AuthenticationHandler<DevAuthOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var role = Request.Headers["X-Dev-Role"].FirstOrDefault();
        var user = Request.Headers["X-Dev-User"].FirstOrDefault() ?? "dev-user";
        if (Context.Connection.RemoteIpAddress is not { } ip || !System.Net.IPAddress.IsLoopback(ip))
            return Task.FromResult(AuthenticateResult.Fail("Local development only."));
        if (string.IsNullOrWhiteSpace(role))
            return Task.FromResult(AuthenticateResult.NoResult());

        var configured = (Context.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value.ValidRoles)
            .DefaultIfEmpty("Administrator").ToArray();
        if (!configured.Contains(role, StringComparer.OrdinalIgnoreCase))
            return Task.FromResult(AuthenticateResult.Fail("Unknown role."));

        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, user),
            new Claim(ClaimTypes.Role, role),
            new Claim("name", user)
        }, "Dev");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "Dev")));
    }
}

public sealed record DevInboundRequest(string Sender, string Subject, string Body, string? Recipients,
    string? ConversationId, string? InReplyTo, string? References);
