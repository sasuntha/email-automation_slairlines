using EmailAutomation.Configuration;
using EmailAutomation.Data;
using EmailAutomation.Domain;
using EmailAutomation.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace EmailAutomation.Tests;

public class AiThreadContextTests
{
    [Fact]
    public async Task ClassificationIncludesRecentThreadContextWithQuotedTextAndPiiFiltered()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(dbOptions);
        await db.Database.EnsureCreatedAsync();

        var category = new EmailCategory { Name = "Baggage" };
        var case_ = new Case { ReferenceNo = "SLK-2026-000003", Status = CaseStatus.New };
        db.Categories.Add(category);
        db.Cases.Add(case_);
        await db.SaveChangesAsync();

        var previousEmail = new Email
        {
            CaseId = case_.Id,
            MailboxKey = "test@example.com",
            GraphMessageId = "previous",
            ImmutableId = "previous",
            ConversationId = "conversation",
            SenderAddress = "customer@example.com",
            Subject = "Checked baggage",
            BodyText = "I have one checked bag. Card 4111 1111 1111 1111.\n> Quoted old message"
        };
        var currentEmail = new Email
        {
            CaseId = case_.Id,
            MailboxKey = "test@example.com",
            GraphMessageId = "current",
            ImmutableId = "current",
            ConversationId = "conversation",
            SenderAddress = "customer@example.com",
            Subject = "Re: Checked baggage",
            BodyText = "What about the second bag?"
        };
        db.Emails.AddRange(previousEmail, currentEmail);
        await db.SaveChangesAsync();
        db.OutgoingReplies.Add(new OutgoingReply
        {
            CaseId = case_.Id,
            EmailId = previousEmail.Id,
            IdempotencyKey = "reply-1",
            ReplyType = ReplyType.Auto,
            SendStatus = SendStatus.Sent,
            Body = "Your first checked bag is included."
        });
        await db.SaveChangesAsync();

        var provider = new CapturingProvider();
        var service = new AiServiceLayer(db, provider, Options.Create(new AiOptions
        {
            MaxInputCharacters = 2_000,
            MaxConcurrency = 1,
            RequestsPerMinute = 60,
            PromptVersion = "test"
        }));

        var result = await service.ClassifyAsync(currentEmail, CancellationToken.None);

        Assert.NotNull(result.Result);
        Assert.Contains("I have one checked bag.", provider.UserContent);
        Assert.Contains("Your first checked bag is included.", provider.UserContent);
        Assert.DoesNotContain("Quoted old message", provider.UserContent);
        Assert.DoesNotContain("4111 1111 1111 1111", provider.UserContent);
        Assert.Contains("**** **** **** 1111", provider.UserContent);
    }

    private sealed class CapturingProvider : IClassificationProvider
    {
        public string UserContent { get; private set; } = "";

        public Task<ProviderResult> ClassifyAsync(string systemPrompt, string userContent, CancellationToken ct)
        {
            UserContent = userContent;
            return Task.FromResult(new ProviderResult(
                """{"category":"Baggage","intent":"Baggage Allowance","language":"en","languageConfidence":0.98,"confidence":0.96,"humanReviewSignal":false,"requestsTransaction":false,"sensitiveContent":false,"multipleIntents":false,"urgency":"normal","travelWithinWindow":false}""",
                10, 5, null));
        }
    }
}
