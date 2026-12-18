using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace EmailAutomation.Tests;

public class DecisionEngineHumanHandlingTests
{
    [Theory]
    [InlineData("pending-human")]
    [InlineData("in-progress")]
    [InlineData("open-escalation")]
    [InlineData("active-assignment")]
    [InlineData("human-reply")]
    public async Task EscalatesCasesWithHumanInvolvement(string involvement)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var case_ = new Case
        {
            ReferenceNo = "SLK-2026-000001",
            Status = involvement switch
            {
                "pending-human" => CaseStatus.PendingHuman,
                "in-progress" => CaseStatus.InProgress,
                _ => CaseStatus.New
            }
        };
        db.Cases.Add(case_);
        await db.SaveChangesAsync();

        var email = new Email
        {
            CaseId = case_.Id,
            MailboxKey = "test@example.com",
            GraphMessageId = "test-message",
            ImmutableId = "test-message",
            ConversationId = "test-conversation",
            SenderAddress = "customer@example.com",
            Subject = "Question",
            BodyText = "Follow-up"
        };
        db.Emails.Add(email);
        await db.SaveChangesAsync();

        if (involvement == "open-escalation")
            db.HumanEscalations.Add(new HumanEscalation
            {
                CaseId = case_.Id,
                Team = "Customer Service",
                ReasonCode = "TEST",
                EscalationReason = "Existing escalation"
            });
        else if (involvement == "active-assignment")
            db.CaseAssignments.Add(new CaseAssignment { CaseId = case_.Id, AgentId = "agent-1" });
        else if (involvement == "human-reply")
            db.OutgoingReplies.Add(new OutgoingReply
            {
                CaseId = case_.Id,
                IdempotencyKey = "human-reply-1",
                ReplyType = ReplyType.Human,
                Body = "We are looking into this."
            });
        await db.SaveChangesAsync();

        var engine = new DecisionEngine(db, new SettingsService(db), Options.Create(new AutomationOptions()));
        var classification = new EmailClassification
        {
            EmailId = email.Id,
            Intent = "Unknown",
            Language = "en",
            ModelName = "test",
            PromptVersion = "test",
            ConfidenceScore = 1
        };
        var match = new FaqMatchResult(true, null, null, 1, 1, null);

        var decision = await engine.DecideAsync(email, classification, match, CancellationToken.None);

        Assert.Equal(DecisionType.Escalate, decision.Decision);
        Assert.Equal("CASE_WITH_HUMAN", decision.ReasonCode);
    }

    [Fact]
    public async Task DoesNotMarkNewCaseAsHumanHandled()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var case_ = new Case { ReferenceNo = "SLK-2026-000002", Status = CaseStatus.New };
        db.Cases.Add(case_);
        await db.SaveChangesAsync();
        var email = new Email
        {
            CaseId = case_.Id,
            MailboxKey = "test@example.com",
            GraphMessageId = "test-message",
            ImmutableId = "test-message",
            ConversationId = "test-conversation",
            SenderAddress = "customer@example.com",
            Subject = "Question",
            BodyText = "Question"
        };
        db.Emails.Add(email);
        await db.SaveChangesAsync();

        var engine = new DecisionEngine(db, new SettingsService(db), Options.Create(new AutomationOptions()));
        var classification = new EmailClassification
        {
            EmailId = email.Id,
            Intent = "Unknown",
            Language = "en",
            ModelName = "test",
            PromptVersion = "test",
            ConfidenceScore = 1
        };
        var match = new FaqMatchResult(true, null, null, 1, 1, null);

        var decision = await engine.DecideAsync(email, classification, match, CancellationToken.None);

        Assert.NotEqual("CASE_WITH_HUMAN", decision.ReasonCode);
    }
}
