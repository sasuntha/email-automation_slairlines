using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using Xunit.Abstractions;

namespace EmailAutomation.Tests;

// Explicit opt-in only. Gemini receives the synthetic text and configured category/intent names.
// The SQL Server context only reads knowledge tables. All test writes go to in-memory SQLite.
public class LiveFaqTests(ITestOutputHelper output)
{
    public sealed class GeminiFactAttribute : FactAttribute
    {
        public GeminiFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("MAIL_TEST_GEMINI_FAQ") != "1")
                Skip = "Set MAIL_TEST_GEMINI_FAQ=1 to allow live Gemini usage and read-only SQL FAQ checks.";
        }
    }

    [GeminiFact]
    public async Task SyntheticRefundInquiry()
    {
        var path = Path.GetFullPath("../../../../../.env", AppContext.BaseDirectory);
        var env = DotNetEnv.Env.NoEnvVars().Load(path).ToDictionary(k => k.Key, v => v.Value);
        var ai = Options.Create(new AiOptions
        {
            Provider = "Gemini", Endpoint = "https://generativelanguage.googleapis.com/v1beta",
            ApiKey = env["Ai__ApiKey"], Model = Environment.GetEnvironmentVariable("MAIL_TEST_CLASSIFIER") ?? env["Ai__Model"], EmbeddingModel = env["Ai__EmbeddingModel"]
        });
        await using var source = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(env["ConnectionStrings__Default"]).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        db.Categories.AddRange(await source.Categories.ToListAsync());
        db.FaqQuestions.AddRange(await source.FaqQuestions.Include(q => q.Examples).ToListAsync());
        db.AutomationRules.AddRange(await source.AutomationRules.ToListAsync());
        db.FaqEmbeddings.AddRange(await source.FaqEmbeddings.Where(e => e.Model == ai.Value.EmbeddingModel).ToListAsync());
        await VerifyAsync("How long does a refund take?", "refund time", false);
        await VerifyAsync("Are service charges refundable?", "service charges", true);

        async Task VerifyAsync(string question, string expectedIntent, bool expectSafeMatch)
        {
            var email = new Email
            {
                GraphMessageId = expectedIntent, ImmutableId = expectedIntent, ConversationId = expectedIntent,
                MailboxKey = "test@example.org", SenderAddress = "sample@example.net",
                Subject = "", BodyText = question
            };
            db.Emails.Add(email);
            await db.SaveChangesAsync();
            var settings = new SettingsService(db);
            await settings.SetAsync("automation.mode", "Automatic");
            using var http = new HttpClient();
            var classifier = new AiServiceLayer(db, new GeminiClassificationProvider(http, ai), ai);
            var result = await classifier.ClassifyAsync(email, default);
            Assert.True(result.Result != null, $"Classification failed: {result.Outcome} {result.Error}");
            var cls = email.Classification!;
            output.WriteLine($"Category {cls.CategoryId}, intent {cls.Intent}, confidence {cls.ConfidenceScore}, language {cls.Language}");
            var embeddings = new EmbeddingService(db, new GeminiEmbeddingProvider(http, ai), ai, NullLogger<EmbeddingService>.Instance);
            var automation = Options.Create(new AutomationOptions());
            var match = await new FaqMatchingService(db, embeddings, automation).MatchAsync(email, cls, default);
            var signals = EmailProcessor.SafetySignals(email);
            var decision = await new DecisionEngine(db, settings, automation).DecideAsync(email, cls, match, default,
                signals.Urgent, signals.Transactional);
            output.WriteLine($"Row {match.Faq?.Id}, score {match.Score}, margin {match.Margin}, {match.Method}, {decision.Decision}, {decision.ReasonCode}");
            Assert.Equal(expectedIntent, cls.Intent);
            Assert.StartsWith("Embedding:", match.Method);
            Assert.NotNull(match.Faq);
            Assert.False(string.IsNullOrWhiteSpace(match.Faq.ApprovedAnswer));
            Assert.Equal(question, match.Faq.CanonicalQuestion);
            if (expectSafeMatch)
            {
                Assert.True(match.Accepted);
                Assert.Equal(DecisionType.AutoReply, decision.Decision);
            }
            else Assert.Equal(DecisionType.Escalate, decision.Decision);
        }
    }
}
