using System.Text.Json;
using System.Text.RegularExpressions;
using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EmailAutomation.Tests;

public class MailSafetyTests : IDisposable
{
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
    private readonly FakeGraph graph = new();
    private readonly IOptions<GraphOptions> config = Options.Create(new GraphOptions
    {
        Mailbox = "inbox@example.org", ClientState = "state", NotificationUrl = "https://example.org/notify",
        AdminAddress = "admin@example.org"
    });
    private readonly SettingsService settings;
    private readonly OutlookSyncService sync;
    private readonly EscalationService escalations;
    private readonly ResponseOrchestrator sender;
    private readonly CaseService cases;
    private readonly Email email = new()
    {
        GraphMessageId = "msg", ImmutableId = "msg", MailboxKey = "inbox@example.org",
        SenderAddress = "a@example.net", ConversationId = "thread", BodyText = "How much checked baggage is allowed?",
        Case = new Case { ReferenceNo = "SLK-2026-000123" }
    };

    public MailSafetyTests()
    {
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        settings = new SettingsService(db);
        sync = new OutlookSyncService(db, graph, NullLogger<OutlookSyncService>.Instance);
        var history = new HistoryService(db);
        cases = new CaseService(db, new ReferenceNumberGenerator(db, Options.Create(new AutomationOptions())), history);
        escalations = new EscalationService(db, settings, history, new AuditService(db), sync);
        sender = new ResponseOrchestrator(db, graph, history, escalations, settings, new OutboxService(db), sync, cases);
        db.OutlookFolders.Add(new OutlookFolder { Purpose = "HumanInspect", FolderName = "humaninspect", GraphFolderId = "human" });
        db.Emails.Add(email);
        db.SaveChanges();
    }

    private MailboxOperations Operations(bool alertsInShadow = false) =>
        new(db, graph, config, settings, escalations, sync, NullLogger<MailboxOperations>.Instance,
            Options.Create(new AutomationOptions { AdminAlertsInShadow = alertsInShadow }));

    public void Dispose() => db.Dispose();

    [Fact]
    public void GraphHeadersAndRemoval()
    {
        using var doc = JsonDocument.Parse("""
            {"value":[{"id":"deleted","@removed":{}},{"id":"m","from":null,"uniqueBody":{"content":"hello"},
            "internetMessageHeaders":[{"name":"in-reply-to","value":"parent"},{"name":"References","value":"refs"},
            {"name":"Auto-Submitted","value":"auto-replied"},{"name":"Precedence","value":"bulk"},
            {"name":"List-Id","value":"list"},{"name":"X-Auto-Response-Suppress","value":"All"}]}]}
            """);
        var msg = Assert.Single(GraphMailboxClient.ParsePage(doc.RootElement).Messages);
        Assert.Equal("", msg.FromAddress);
        Assert.Equal("hello", msg.UniqueHtml);
        Assert.Equal(("parent","refs","auto-replied","bulk","list","All"),
            (msg.InReplyTo, msg.References, msg.AutoSubmitted, msg.Precedence, msg.ListId, msg.AutoResponseSuppress));
    }

    [Fact]
    public async Task MixedBatchProcessesValidItemsExactlyOnceAndQueuesLifecycleWork()
    {
        using var payload = JsonDocument.Parse("""
            [{"clientState":"wrong"},{"clientState":"state"},{"clientState":"state","resourceData":{"id":"a"}},
             {"clientState":"state","resourceData":{"id":"a"}},{"clientState":"state","lifecycleEvent":"missed","subscriptionId":"s"}]
            """);
        var service = new WebhookNotificationService(db, config, NullLogger<WebhookNotificationService>.Instance);
        Assert.Equal(2, await service.HandleAsync(payload.RootElement, default));
        Assert.True(db.Emails.Single(e => e.GraphMessageId == "a").ObservationOnly);
        Assert.Single(db.OutboxMessages.Where(o => o.Type == "graph-lifecycle"));
    }

    [Fact]
    public async Task ExampleClientStateCannotActivateOrAcceptNotifications()
    {
        config.Value.ClientState = "CHANGE_ME_RANDOM";
        await new SubscriptionService(db, graph, config).RunAsync(default);
        Assert.Equal(0, graph.Subscriptions);
        using var payload = JsonDocument.Parse("""[{"clientState":"CHANGE_ME_RANDOM","resourceData":{"id":"fake"}}]""");
        var service = new WebhookNotificationService(db, config, NullLogger<WebhookNotificationService>.Instance);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.HandleAsync(payload.RootElement, default));
        Assert.Empty(db.OutboxMessages);
    }

    [Theory]
    [InlineData("http://mail.example.org/notify")]
    [InlineData("https://your-host.example.com/api/webhooks/microsoft-graph")]
    [InlineData("https://localhost/notify")]
    public async Task InvalidWebhookUrlDoesNotStartSubscription(string url)
    {
        config.Value.NotificationUrl = url;
        await new SubscriptionService(db, graph, config).RunAsync(default);
        Assert.Equal(0, graph.Subscriptions);
    }

    [Theory]
    [InlineData("Shadow", EmailProcessingStatus.Held, 0)]
    [InlineData("HumanApprovedDrafts", EmailProcessingStatus.PendingHuman, 1)]
    [InlineData("Automatic", EmailProcessingStatus.PendingHuman, 1)]
    public async Task WebhookMailRecoversFromInitial404AndRoutesOnce(string mode, EmailProcessingStatus expected, int moves)
    {
        await DbInitializer.SeedAsync(db);
        await settings.SetAsync("automation.mode", mode);
        using var payload = JsonDocument.Parse("""[{"clientState":"state","resourceData":{"id":"new"}}]""");
        var service = new WebhookNotificationService(db, config, NullLogger<WebhookNotificationService>.Instance);
        Assert.Equal(1, await service.HandleAsync(payload.RootElement, default));
        var item = await db.Emails.SingleAsync(e => e.GraphMessageId == "new");
        var processor = Processor();
        graph.FolderError = System.Net.HttpStatusCode.NotFound;
        item.ProcessingStatus = EmailProcessingStatus.Processing;
        await processor.ProcessAsync(item, "test", default);
        Assert.Equal(EmailProcessingStatus.Queued, item.ProcessingStatus);
        Assert.Equal(0, graph.BodyReads);
        graph.FolderError = null;
        graph.Message = new GraphMessage("new", "new-thread", null, null, null, "test@example.net",
            null, config.Value.Mailbox, "Baggage", "How much checked baggage is allowed?", DateTime.UtcNow, false);
        try
        {
            item.ProcessingStatus = EmailProcessingStatus.Processing;
            await processor.ProcessAsync(item, "test", default);
            Assert.Equal(expected, item.ProcessingStatus);
            Assert.Equal("Rules", item.Classification?.ModelName);
            var usage = Assert.Single(db.AiProcessingLogs);
            Assert.Equal("Rules", usage.ModelName);
            Assert.Equal(0m, usage.EstimatedCost);
            Assert.Single(db.ReplyDecisions);
            Assert.Equal(0, await service.HandleAsync(payload.RootElement, default));
            await sync.ProcessPendingAsync(10, default);
            Assert.Equal(moves, graph.Moves);
            Assert.Equal(moves, await db.HumanEscalations.CountAsync());
            Assert.Empty(db.OutgoingReplies);
        }
        finally
        {
            if (item.BodyReference is not null) File.Delete(Path.Combine(Path.GetTempPath(), item.BodyReference));
        }
    }

    [Fact]
    public async Task DeltaSkipsOldMailAndDeduplicates()
    {
        var service = new ReconciliationService(db, graph, config, settings, NullLogger<ReconciliationService>.Instance);
        await service.RunAsync(default);
        await service.RunAsync(default);
        Assert.False(await db.Emails.AnyAsync(e => e.GraphMessageId == "old"));
        Assert.Null((await db.Emails.SingleAsync(e => e.GraphMessageId == "new")).BodyText);
        Assert.Equal("cursor", await settings.GetAsync("graph.inboxDeltaV2"));
    }

    [Fact]
    public async Task RenewThenRecreate()
    {
        var service = new SubscriptionService(db, graph, config);
        await service.RunAsync(default);
        await service.RunAsync(default, "reauthorizationRequired", "s1");
        await service.RunAsync(default, "subscriptionRemoved", "s1");
        Assert.Equal(1, graph.Renewals);
        Assert.Equal(2, graph.Subscriptions);
    }

    [Theory]
    [InlineData("From: Colombo\nTo: London", "From: Colombo\nTo: London")]
    [InlineData("From: Colombo\nTo: London\nDate: 12 Dec", "From: Colombo\nTo: London\nDate: 12 Dec")]
    [InlineData("Please check my flight\nFrom: Colombo\nTo: London\nDate: 12 Dec\nFlight cancelled", "Please check my flight\nFrom: Colombo\nTo: London\nDate: 12 Dec\nFlight cancelled")]
    [InlineData("Please check my flight\nFrom: Alice\nDate: 12 Dec\nSubject: Original", "Please check my flight")]
    [InlineData("New baggage question\nFrom: Alice\nSent: Wednesday\nTo: Bob\nSubject: refund", "New baggage question")]
    [InlineData("New baggage question\nOn Wed, Alice wrote:\n> urgent", "New baggage question")]
    [InlineData("ප්‍රශ්නයක් තිබේ\nSent from my iPhone", "ප්‍රශ්නයක් තිබේ")]
    [InlineData("பயண விவரங்கள்\n> old", "பயண விவரங்கள்")]
    public void SplitHistory(string body, string expected) => Assert.Equal(expected, HtmlText.StripQuotedHistory(body));

    [Fact]
    public void SafetySignalsOnlyConsiderCurrentText()
    {
        email.BodyText = "What is the allowance?\nFrom: Agent\nSent: Monday\nTo: customer\nPlease refund today";
        // Without a subject the block is ambiguous. Retain it so safety checks cannot miss a request.
        Assert.Equal((true,true), EmailProcessor.SafetySignals(email));
        email.BodyText = "What is the allowance?\nFrom: Agent\nSent: Monday\nTo: customer\nSubject: Old request\nPlease refund today";
        Assert.Equal((false,false), EmailProcessor.SafetySignals(email));
        email.UniqueText = "Please cancel my booking tomorrow";
        Assert.Equal((true,true), EmailProcessor.SafetySignals(email));
        email.UniqueText = "Okay";
        Assert.Equal((false,false), EmailProcessor.SafetySignals(email));
    }

    [Fact]
    public void ShortSubsetDoesNotProducePerfectScore()
    {
        var faq = new FaqQuestion { CanonicalQuestion = "checked baggage allowance international flights" };
        Assert.True(FaqMatchingService.LexicalScore(["checked", "baggage"], faq) < 0.5m);
    }

    [Fact]
    public async Task RepairRequeuesMissingMoveOnlyOnce()
    {
        await settings.SetAsync("automation.mode", "Automatic");
        email.ProcessingStatus = EmailProcessingStatus.PendingHuman;
        await db.SaveChangesAsync();
        var ops = Operations();
        await ops.RunAsync(default);
        await ops.RunAsync(default);
        Assert.Equal("HumanInspect", Assert.Single(db.OutlookSyncActions).FolderName);
    }

    [Fact]
    public async Task ThreeDeltaFailuresRaiseOneAlertAndSuccessResets()
    {
        await settings.SetAsync("automation.mode", "Automatic");
        await settings.SetAsync("operations.digestAt", DateTime.UtcNow.ToString("O"));
        var service = new ReconciliationService(db, graph, config, settings, NullLogger<ReconciliationService>.Instance);
        var ops = Operations();
        graph.FailSync = true;
        for (int i = 0; i < 3; i++) await Assert.ThrowsAsync<HttpRequestException>(() => service.RunAsync(default));
        await ops.RunAsync(default);
        await ops.RunAsync(default);
        Assert.Equal(1, graph.Digests);
        graph.FailSync = false;
        await service.RunAsync(default);
        Assert.Equal("0", await settings.GetAsync("graph.failures"));
    }

    [Theory]
    [InlineData("mailer-daemon@example.net", "SYSTEM_SENDER")]
    [InlineData("newsletter@example.net", "SYSTEM_SENDER")]
    [InlineData("blocked@example.net", "SUPPRESSION_LIST")]
    [InlineData("blocked@example.org", "SUPPRESSION_LIST")]
    [InlineData("colleague@example.org", "OWN_DOMAIN")]
    [InlineData("passenger@example.net", "ATTACHMENT")]
    public void SenderFiltersHavePriorityOverAttachments(string address, string reason)
    {
        email.SenderAddress = address;
        email.HasAttachments = true;
        var safety = MessageSafety.Evaluate(email, config.Value.Mailbox, new HashSet<string>
            { "blocked@example.net", "blocked@example.org" });
        Assert.Equal(reason, safety.Reason);
        Assert.True(safety.Ignore);
        Assert.Equal(reason is "OWN_DOMAIN" or "ATTACHMENT", safety.RequiresHumanReview);
    }

    [Fact]
    public void SpamWithAttachmentIsIgnored()
    {
        email.HasAttachments = true;
        email.SpamVerdict = "Spam";
        var result = MessageSafety.Evaluate(email, config.Value.Mailbox, new HashSet<string>());
        Assert.Equal("SPAM_SPAM", result.Reason);
        Assert.False(result.RequiresHumanReview);
    }

    [Theory]
    [InlineData("list-Unsubscribe", "<mailto:leave@example.org>", true)]
    [InlineData("X-Autoreply", "yes", true)]
    [InlineData("X-AutoRespond", "Auto-replied", true)]
    [InlineData("X-Autoreply", "No", false)]
    [InlineData("X-Autorespond", " false ", false)]
    [InlineData("X-Autoreply", "0", false)]
    [InlineData("List-Unsubscribe", "", false)]
    public void AdditionalHeadersApplyBeforeAttachmentReview(string name, string value, bool automated)
    {
        var item = JsonSerializer.SerializeToElement(new { id = "test", internetMessageHeaders = new[] { new { name, value } } });
        email.HasAttachments = true;
        email.IsAutoGenerated = GraphMailboxClient.Map(item).HasAutomaticMailHeader;
        var result = MessageSafety.Evaluate(email, config.Value.Mailbox, new HashSet<string>());
        Assert.Equal(automated, result.IsAutoGenerated);
        Assert.Equal(!automated, result.RequiresHumanReview);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task ShadowAlertsOnlyOnRepeatedFailuresAndNeverMovesMail(bool enabled, int alerts)
    {
        await settings.SetAsync("automation.mode", "Shadow");
        email.ProcessingStatus = EmailProcessingStatus.PendingHuman;
        var ops = Operations(enabled);
        await settings.SetAsync("graph.failures", "2");
        await ops.RunAsync(default);
        Assert.Equal(0, graph.Digests);
        await settings.SetAsync("graph.failures", "3");
        await ops.RunAsync(default);
        await ops.RunAsync(default);
        Assert.Equal(alerts, graph.Digests);
        Assert.Null(await settings.GetAsync("operations.digestAt"));
        Assert.Equal(0, graph.FolderReads);
        Assert.Empty(db.OutlookSyncActions);
        await settings.SetAsync("graph.failures", "0");
        await ops.RunAsync(default);
        await settings.SetAsync("graph.failures", "3");
        await ops.RunAsync(default);
        Assert.Equal(alerts * 2, graph.Digests);
    }

    [Theory]
    [InlineData(404, 1)]
    [InlineData(403, 2)]
    [InlineData(429, 2)]
    [InlineData(500, 2)]
    public async Task OnlyMissingMessagesStopFolderRecovery(int status, int expectedReads)
    {
        await settings.SetAsync("automation.mode", "Automatic");
        email.ProcessingStatus = EmailProcessingStatus.PendingHuman;
        email.Case!.Status = CaseStatus.PendingHuman;
        await db.SaveChangesAsync();
        graph.FolderError = (System.Net.HttpStatusCode)status;
        var ops = Operations();
        await ops.RunAsync(default);
        await db.Entry(email).ReloadAsync();
        Assert.Equal(status == 404 ? "GRAPH_MESSAGE_NOT_FOUND" : null, email.IgnoreReason);
        email.FolderCheckedAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();
        await ops.RunAsync(default);
        Assert.Equal(expectedReads, graph.FolderReads);
        Assert.Equal(CaseStatus.PendingHuman, (await db.Cases.SingleAsync()).Status);
        Assert.Empty(db.OutlookSyncActions);
    }

    [Fact]
    public void HeadersAndAttachments()
    {
        SafetyResult Check() => MessageSafety.Evaluate(email, config.Value.Mailbox, new HashSet<string>());
        email.BodyText = "Please explain Auto-Submitted: auto-generated";
        email.SenderAddress = "rooted@example.net";
        Assert.False(Check().Ignore);
        email.SenderAddress = "administrator@example.org";
        Assert.True(Check().RequiresHumanReview);
        email.SenderAddress = config.Value.Mailbox;
        Assert.False(Check().RequiresHumanReview);
        email.SenderAddress = "a@example.net";
        email.HasAttachments = true;
        Assert.True(Check().RequiresHumanReview);
        email.HasAttachments = false;
        email.ListId = "list";
        Assert.True(Check().IsAutoGenerated);
    }

    [Theory]
    [InlineData(true,false,"URGENT")]
    [InlineData(false,true,"TRANSACTIONAL_REQUEST")]
    public async Task SafetyOverridesAi(bool urgent, bool transaction, string code)
    {
        await settings.SetAsync("automation.mode", "Automatic");
        var engine = new DecisionEngine(db, settings, Options.Create(new AutomationOptions()));
        var decision = await engine.DecideAsync(email, new EmailClassification { Urgency = Priority.Normal },
            new FaqMatchResult(true, null, null, 1, 1, null), default, urgent, transaction);
        Assert.Equal(code, decision.ReasonCode);
        Assert.Equal(DecisionType.Escalate, decision.Decision);
        Assert.Contains("scoringMethod", decision.ChecksJson);
    }

    private async Task<FaqQuestion> PrepareAsync()
    {
        await settings.SetAsync("automation.mode", "Automatic");
        var category = new EmailCategory { Name = "Baggage" };
        var faq = new FaqQuestion { Category = category, FaqId = 1, Version = 1, Intent = "Allowance",
            ApprovalStatus = ApprovalStatus.Approved, EffectiveFrom = DateTime.UtcNow.AddDays(-1),
            CanonicalQuestion = "Checked baggage allowance", ApprovedAnswer = "Sample answer" };
        db.FaqQuestions.Add(faq);
        db.AutomationRules.Add(new AutomationRule { Category = category, AutoReplyEnabled = true, Mode = AutomationMode.Automatic });
        email.Classification = new EmailClassification { Category = category, Intent = faq.Intent, Language = "en",
            ModelName = "test", PromptVersion = "test", Urgency = Priority.Normal };
        await db.SaveChangesAsync();
        return faq;
    }

    [Fact]
    public async Task IntentAndEmbeddingsAreRequired()
    {
        await PrepareAsync();
        var embeddings = new EmbeddingService(db, new NullEmbeddingProvider(), Options.Create(new AiOptions()), NullLogger<EmbeddingService>.Instance);
        var matcher = new FaqMatchingService(db, embeddings, Options.Create(new AutomationOptions()));
        var cls = email.Classification!;
        Assert.Equal("embeddings-unavailable", (await matcher.MatchAsync(email, cls, default)).FailedStep);
        cls.Intent = "Lost";
        Assert.Equal("no-candidate", (await matcher.MatchAsync(email, cls, default)).FailedStep);
    }

    [Theory]
    [InlineData("valid",1,1)]
    [InlineData("paused",0,0)]
    [InlineData("shadow",0,0)]
    [InlineData("pause-after-draft",1,0)]
    [InlineData("withdraw",1,0)]
    [InlineData("language",1,0)]
    public async Task SendTimeGuards(string scenario, int drafts, int sent)
    {
        var faq = await PrepareAsync();
        await sender.QueueAutoReplyAsync(email, email.Case!, faq, default);
        if (scenario == "paused") await settings.SetAsync("automation.paused", "true");
        if (scenario == "shadow") await settings.SetAsync("automation.mode", "Shadow");
        graph.AfterDraft = async () =>
        {
            if (scenario == "pause-after-draft") await settings.SetAsync("automation.paused", "true");
            if (scenario == "withdraw") faq.IsActive = false;
            if (scenario == "language") faq.LanguageCode = "ta";
            await db.SaveChangesAsync();
        };
        await sender.SendPendingAsync(10, default);
        Assert.Equal(drafts, graph.Drafts);
        Assert.Equal(sent, graph.Sent);
        Assert.Equal(sent == 1 ? SendStatus.Sent : SendStatus.Cancelled, (await db.OutgoingReplies.AsNoTracking().SingleAsync()).SendStatus);
    }

    [Theory]
    [InlineData("draft", SendStatus.Sent)]
    [InlineData("other", SendStatus.SendUnknown)]
    public async Task UncertainDispatchNeverResends(string sentId, SendStatus expected)
    {
        var faq = await PrepareAsync();
        var reply = await sender.QueueAutoReplyAsync(email, email.Case!, faq, default);
        reply.SendStatus = SendStatus.SendUnknown;
        reply.DraftMessageId = "draft";
        reply.SendStartedAt = DateTime.UtcNow.AddMinutes(-2);
        await db.SaveChangesAsync();
        graph.SentId = sentId;
        await sender.SendPendingAsync(10, default);
        Assert.Equal(0, graph.Sent);
        Assert.Equal(expected, reply.SendStatus);
        if (expected == SendStatus.Sent) Assert.Equal(CaseStatus.Answered, email.Case!.Status);
    }

    [Fact]
    public async Task StalledSendingEscalatesWithoutRetryAndDigestIsDaily()
    {
        var faq = await PrepareAsync();
        var reply = await sender.QueueAutoReplyAsync(email, email.Case!, faq, default);
        reply.SendStatus = SendStatus.Sending;
        reply.SendStartedAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();
        var ops = Operations();
        await ops.RunAsync(default);
        await ops.RunAsync(default);
        Assert.Equal(0, graph.Sent);
        Assert.Equal(1, graph.Digests);
        Assert.Single(db.HumanEscalations);
        Assert.Equal("HumanInspect", db.OutlookSyncActions.Single().FolderName);
    }

    [Fact]
    public async Task OnlyLinkedCaseCanReplaceConversationOwner()
    {
        var original = email.Case!;
        db.EmailThreads.Add(new EmailThread { ConversationId = email.ConversationId, Case = original });
        await db.SaveChangesAsync();
        await cases.CreateNewAsync(email, default);
        Assert.Equal(original.Id, db.EmailThreads.Single().CaseId);
        var linked = await cases.CreateNewAsync(email, default, original.Id);
        Assert.Equal(linked.Id, db.EmailThreads.Single().CaseId);
    }

    [Fact]
    public void SqlEnumChecksAgreeWithDomain()
    {
        var sql = File.ReadAllText(Path.GetFullPath("../../../../../database/sql/02_constraints.sql", AppContext.BaseDirectory));
        var checks = Regex.Matches(sql, @"CHECK \(\[(\w+)\] IN \(([^)]+)\)\)");
        Assert.True(checks.Count >= 18);
        foreach (Match check in checks)
        {
            var values = check.Groups[2].Value.Replace("'", "").Split(',');
            var types = typeof(SendStatus).Assembly.GetTypes().Where(t => t.IsEnum && t.Namespace == typeof(SendStatus).Namespace);
            Assert.Contains(types, t => Enum.GetNames(t).Order().SequenceEqual(values.Order()));
        }
    }

    [Theory]
    [InlineData("How long does a refund take?", false)]
    [InlineData("What is your refund policy?", false)]
    [InlineData("Can you refund my booking?", true)]
    [InlineData("Please check my refund status", true)]
    [InlineData("What is your refund policy? Please refund me.", true)]
    [InlineData("Refund", true)]
    public void RefundInformationVsAction(string text, bool expected)
    {
        email.Subject = "Refund";
        email.UniqueText = text;
        Assert.Equal(expected, EmailProcessor.SafetySignals(email).Transactional);
        email.Subject = "Refund my ticket";
        Assert.True(EmailProcessor.SafetySignals(email).Transactional);
    }

    [Fact]
    public async Task NewMailRetriesFolder404AndEscalatesAtDeliveryLimit()
    {
        await settings.SetAsync("automation.mode", "Automatic");
        await settings.SetAsync("max.delivery.count", "2");
        email.Case = null;
        email.CaseId = null;
        email.BodyText = null;
        email.ProcessingStatus = EmailProcessingStatus.Processing;
        graph.FolderError = System.Net.HttpStatusCode.NotFound;
        var processor = Processor();
        await processor.ProcessAsync(email, "test", default);
        await db.Entry(email).ReloadAsync();
        Assert.Equal(EmailProcessingStatus.Queued, email.ProcessingStatus);
        Assert.Null(email.IgnoreReason);
        Assert.Equal(1, email.Attempts);
        Assert.Empty(db.HumanEscalations);

        email.ProcessingStatus = EmailProcessingStatus.Processing;
        await processor.ProcessAsync(email, "test", default);
        Assert.Equal(2, graph.FolderReads);
        Assert.Equal(EmailProcessingStatus.Failed, email.ProcessingStatus);
        Assert.Single(db.HumanEscalations);
    }

    [Fact]
    public async Task ReplayOfUncasedMissingMailRechecksInbox()
    {
        var replay = new Email { GraphMessageId = "replay", IgnoreReason = "GRAPH_MESSAGE_NOT_FOUND",
            ProcessingStatus = EmailProcessingStatus.Processing };
        Assert.False(await sync.IsOutsideInboxAsync(replay, default));
        Assert.Null(replay.IgnoreReason);
        Assert.Equal(1, graph.FolderReads);
    }

    [Theory]
    [InlineData(true, EmailProcessingStatus.Processing)]
    [InlineData(false, EmailProcessingStatus.PendingHuman)]
    public async Task MissingMailWithCaseOrPendingReviewStopsLookup(bool hasCase, EmailProcessingStatus status)
    {
        var item = new Email { GraphMessageId = "missing", CaseId = hasCase ? 1 : null, ProcessingStatus = status };
        graph.FolderError = System.Net.HttpStatusCode.NotFound;
        Assert.True(await sync.IsOutsideInboxAsync(item, default));
        Assert.Equal("GRAPH_MESSAGE_NOT_FOUND", item.IgnoreReason);
        Assert.True(await sync.IsOutsideInboxAsync(item, default));
        Assert.Equal(1, graph.FolderReads);
    }

    private EmailProcessor Processor()
    {
        var history = new HistoryService(db);
        var ai = Options.Create(new AiOptions());
        var automation = Options.Create(new AutomationOptions());
        var embeddings = new EmbeddingService(db, new NullEmbeddingProvider(), ai, NullLogger<EmbeddingService>.Instance);
        return new EmailProcessor(db, graph, settings, new SuppressionService(db), cases,
            new AiServiceLayer(db, new RulesClassificationProvider(), ai),
            new FaqMatchingService(db, embeddings, automation), new DecisionEngine(db, settings, automation),
            escalations, sender, sync, history, new FileBodyStore(Options.Create(new StorageOptions { Root = Path.GetTempPath() })),
            config, NullLogger<EmailProcessor>.Instance);
    }

    [Theory]
    [InlineData("Shadow")]
    [InlineData("Automatic")]
    public async Task HumanFolderBlocksHydrationClassificationAndAllMoves(string mode)
    {
        await settings.SetAsync("automation.mode", mode);
        graph.Parent = "human";
        email.BodyText = null;
        email.ProcessingStatus = EmailProcessingStatus.Processing;
        await Processor().ProcessAsync(email, "test", default);
        Assert.Equal(EmailProcessingStatus.ManuallyHandled, email.ProcessingStatus);
        Assert.Equal(0, graph.BodyReads);
        Assert.Empty(db.AiProcessingLogs);
        Assert.Empty(db.OutgoingReplies);
        foreach (var purpose in new[] { "HumanInspect", "Ignored", "Automated" })
            await sync.EnqueueFolderMoveAsync(email.Id, purpose, default);
        await sync.ProcessPendingAsync(10, default);
        Assert.All(db.OutlookSyncActions, action => Assert.Equal(SyncStatus.Skipped, action.Status));
        Assert.Equal(0, graph.Moves);
    }

    [Fact]
    public async Task HumanMovesMailAfterDraftBeforeSend()
    {
        var faq = await PrepareAsync();
        await sender.QueueAutoReplyAsync(email, email.Case!, faq, default);
        graph.AfterDraft = () => { graph.Parent = "human"; return Task.CompletedTask; };
        await sender.SendPendingAsync(10, default);
        Assert.Equal(1, graph.Drafts);
        Assert.Equal(0, graph.Sent);
        Assert.Equal(SendStatus.Cancelled, db.OutgoingReplies.Single().SendStatus);
    }

    private sealed class QueryEmbedding : IEmbeddingProvider
    {
        public bool IsConfigured => true;
        public Task<EmbeddingProviderResult> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct)
        {
            Assert.Contains("How long does a refund take?", Assert.Single(inputs));
            return Task.FromResult(new EmbeddingProviderResult([[1f, 0f]], 0, null));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MatchStoredAnswerOrEscalateCloseAlternative(bool close)
    {
        var faq = await PrepareAsync();
        email.UniqueText = "How long does a refund take?";
        faq.Intent = email.Classification!.Intent = "refund time";
        faq.CanonicalQuestion = email.UniqueText;
        email.Classification.ConfidenceScore = 1;
        var other = new FaqQuestion { CategoryId = faq.CategoryId, Intent = faq.Intent, FaqId = 2, Version = 1,
            CanonicalQuestion = "What is the usual refund processing period?", ApprovedAnswer = "Different answer",
            ApprovalStatus = ApprovalStatus.Approved, EffectiveFrom = faq.EffectiveFrom };
        db.FaqQuestions.Add(other);
        await db.SaveChangesAsync();
        FaqEmbedding Row(FaqQuestion q, float[] vector) => new() { Model = "test", QuestionId = q.Id,
            Dimensions = 2, SourceText = q.CanonicalQuestion, Vector = VectorMath.ToBytes(vector) };
        db.FaqEmbeddings.AddRange(Row(faq, [1,0]), Row(other, close ? [0.9748f,0.2231f] : [0,1]));
        await db.SaveChangesAsync();
        var service = new EmbeddingService(db, new QueryEmbedding(), Options.Create(new AiOptions { EmbeddingModel = "test" }),
            NullLogger<EmbeddingService>.Instance);
        var automation = Options.Create(new AutomationOptions());
        var match = await new FaqMatchingService(db, service, automation).MatchAsync(email, email.Classification, default);
        var decision = await new DecisionEngine(db, settings, automation).DecideAsync(email, email.Classification, match, default);
        Assert.Equal(faq.Id, match.Faq!.Id);
        if (close)
        {
            Assert.Equal("ambiguous-match", match.FailedStep);
            Assert.Equal(DecisionType.Escalate, decision.Decision);
            return;
        }
        Assert.Equal(DecisionType.AutoReply, decision.Decision);
        var reply = await sender.QueueAutoReplyAsync(email, email.Case!, match.Faq, default);
        Assert.StartsWith(faq.ApprovedAnswer, reply.Body);
        await sender.SendPendingAsync(10, default);
        Assert.Equal(1, graph.Sent);
    }

    private class FakeGraph : IGraphMailboxClient
    {
        public bool IsConfigured => true;
        public string SentId = "other";
        public bool FailSync;
        public int Drafts, Sent, Digests, Subscriptions, Renewals, Moves, BodyReads;
        public Func<Task>? AfterDraft;
        public string Parent = "inbox";
        public Task<string> InboxIdAsync(CancellationToken ct) => Task.FromResult("inbox");
        public int FolderReads;
        public System.Net.HttpStatusCode? FolderError;
        public Task<string?> GetParentFolderIdAsync(string id, CancellationToken ct)
        {
            FolderReads++;
            if (FolderError is not null) throw new HttpRequestException("Folder lookup failed", null, FolderError);
            return Task.FromResult<string?>(Parent);
        }
        public async Task<string> CreateReplyDraftAsync(string id, string subject, string html, string[]? to, string[]? cc, string[]? bcc, CancellationToken ct)
        {
            Drafts++;
            if (AfterDraft != null) await AfterDraft();
            return "draft";
        }
        public Task SendDraftAsync(string id, CancellationToken ct) { Sent++; return Task.CompletedTask; }
        public Task SendDigestAsync(string text, CancellationToken ct) { Digests++; return Task.CompletedTask; }
        public Task<(string Id, DateTime ExpiresAt)> CreateSubscriptionAsync(CancellationToken ct) =>
            Task.FromResult(("s" + ++Subscriptions, DateTime.UtcNow.AddDays(2)));
        public Task RenewSubscriptionAsync(string id, DateTime expiresAt, CancellationToken ct) { Renewals++; return Task.CompletedTask; }
        public Task<GraphDeltaPage> DeltaAsync(string? cursor, CancellationToken ct)
        {
            if (FailSync) throw new HttpRequestException();
            GraphMessage Item(string id, int days) => new(id, "", null, null, null, "", null, "", "", "", DateTime.UtcNow.AddDays(days), false);
            return Task.FromResult(new GraphDeltaPage([Item("old",-1),Item("new",1)], null, "cursor"));
        }
        public GraphMessage? Message;
        public Task<GraphMessage> GetMessageAsync(string id, CancellationToken ct)
        {
            BodyReads++;
            return Task.FromResult(Message ?? throw new InvalidOperationException());
        }
        public Task<bool> DraftExistsAsync(string id, CancellationToken ct) => throw new NotImplementedException();
        public Task<GraphMessage?> FindSentAsync(string id, string subject, string recipient, CancellationToken ct) =>
            Task.FromResult<GraphMessage?>(new GraphMessage(SentId, id, null, null, null, "", null, recipient, subject, "", DateTime.UtcNow, false));
        public Task MoveAsync(string id, string destination, CancellationToken ct) { Moves++; return Task.CompletedTask; }
        public Task<string> EnsureFolderAsync(string name, CancellationToken ct) => throw new NotImplementedException();
        public Task<GraphDeltaPage> SentItemsAsync(DateTime since, string? link, CancellationToken ct) => throw new NotImplementedException();
    }
}
