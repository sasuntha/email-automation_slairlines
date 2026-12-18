using EmailAutomation.Domain;
using EmailAutomation.Services;
using Xunit;

namespace EmailAutomation.Tests;

public class SentReplyReconciliationTests
{
    private const string Mailbox = "support@example.com";
    private const string Customer = "customer@example.com";

    private static Case NewCase(CaseStatus status = CaseStatus.PendingHuman) =>
        new()
        {
            Id = 1,
            Status = status,
            Emails = { new Email { Direction = EmailDirection.In, ConversationId = "conversation-1" } },
            Participants = { new CaseParticipant { EmailAddress = Customer, AuthorisationStatus = AuthorisationStatus.Authorised } },
            Escalations = { new HumanEscalation { Status = EscalationStatus.Open } }
        };

    private static GraphMessage NewMessage(string from = Mailbox, string recipients = Customer, string conversationId = "conversation-1") =>
        new("sent-1", conversationId, null, null, null, from, null, recipients, "Re: Help", "<p>We can help.</p>",
            DateTime.UtcNow, false, DateTime.UtcNow);

    [Fact]
    public void MatchesOutlookReplyToOpenHumanCase()
    {
        Assert.True(SentReplyReconciliationService.IsHumanReplyForCase(NewCase(), NewMessage(), Mailbox));
    }

    [Theory]
    [InlineData("wrong@example.com", "customer@example.com", "conversation-1")]
    [InlineData("support@example.com", "unrelated@example.com", "conversation-1")]
    [InlineData("support@example.com", "customer@example.com", "other-conversation")]
    public void RejectsWrongSenderRecipientOrConversation(string from, string recipients, string conversationId)
    {
        Assert.False(SentReplyReconciliationService.IsHumanReplyForCase(
            NewCase(), NewMessage(from, recipients, conversationId), Mailbox));
    }

    [Fact]
    public void DoesNotMatchCasesWithoutActiveHumanEscalation()
    {
        var case_ = NewCase();
        case_.Escalations[0].Status = EscalationStatus.Resolved;
        Assert.False(SentReplyReconciliationService.IsHumanReplyForCase(case_, NewMessage(), Mailbox));
    }
}
