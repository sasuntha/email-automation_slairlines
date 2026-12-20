using EmailAutomation.Domain;
using EmailAutomation.Services;
using Xunit;

namespace EmailAutomation.Tests;

public class ReferenceNumberTests
{
    [Theory]
    [InlineData("Re: Refund Enquiry [Ref: SLK-2026-000184]", "SLK-2026-000184")]
    [InlineData("slk 2026 000184", "SLK-2026-000184")]
    [InlineData("Ref SLK_2026_000184 please", "SLK-2026-000184")]
    [InlineData("booking ABC123", "")]
    public void ParsesTolerantly(string input, string expected)
    {
        var ok = ReferenceNumber.TryParse(input, out var value);
        Assert.Equal(expected == "" ? false : true, ok);
        if (expected != "") Assert.Equal(expected, value);
    }
}

public class ClassificationValidatorTests
{
    private static readonly HashSet<string> Categories = new(StringComparer.OrdinalIgnoreCase) { "Baggage", "Other" };
    private static readonly HashSet<string> Intents = new(StringComparer.OrdinalIgnoreCase) { "Baggage Allowance", "Unknown" };

    private const string Valid = """
        {"category":"Baggage","intent":"Baggage Allowance","language":"en","languageConfidence":0.98,
         "confidence":0.96,"humanReviewSignal":false,"requestsTransaction":false,"sensitiveContent":false,
         "multipleIntents":false,"urgency":"normal","travelWithinWindow":false}
        """;

    [Fact]
    public void AcceptsValidContract()
    {
        var (result, error) = ClassificationValidator.Parse(Valid, Categories, Intents);
        Assert.Null(error);
        Assert.Equal("Baggage", result!.Category);
        Assert.Equal(0.96m, result.Confidence);
    }

    [Fact]
    public void RejectsMissingField()
    {
        var json = Valid.Replace("\"urgency\":\"normal\",", "");
        var (result, error) = ClassificationValidator.Parse(json, Categories, Intents);
        Assert.Null(result);
        Assert.Contains("urgency", error);
    }

    [Fact]
    public void RejectsUnknownCategory()
    {
        var json = Valid.Replace("\"Baggage\"", "\"Flight Changes\"", StringComparison.Ordinal);
        var (result, error) = ClassificationValidator.Parse(json, Categories, Intents);
        Assert.Null(result);
        Assert.Contains("Unknown category", error);
    }

    [Fact]
    public void RejectsExtraField()
    {
        var json = Valid.TrimEnd()[..^1] + ",\"faqId\":12}";
        var (result, error) = ClassificationValidator.Parse(json, Categories, Intents);
        Assert.Null(result);
        Assert.Contains("faqId", error);
    }
}

public class SafetyFilterTests
{
    private static Email New(string sender, string subject, string body, bool attachments = false) =>
        new() { SenderAddress = sender, Subject = subject, BodyText = body, HasAttachments = attachments };

    [Fact]
    public void IgnoresAutoSubmittedMail()
    {
        var email = New("a@b.com", "Hi", "Thanks");
        email.AutoSubmitted = "auto-replied";
        var result = MessageSafety.Evaluate(email, "", new HashSet<string>());
        Assert.True(result.Ignore);
        Assert.Equal("AUTO_GENERATED", result.Reason);
    }

    [Fact]
    public void IgnoresSystemSender()
    {
        var result = MessageSafety.Evaluate(New("no-reply@b.com", "Delivery", "Your message was delivered"), "", new HashSet<string>());
        Assert.True(result.Ignore);
    }

    [Fact]
    public void IgnoresSuppressedDomain()
    {
        var result = MessageSafety.Evaluate(New("x@spam.example", "Offer", "Buy now"), "", new HashSet<string> { "spam.example" });
        Assert.True(result.Ignore);
        Assert.True(result.IsSuppressed);
    }

    [Fact]
    public void IgnoresEmptyBody()
    {
        var result = MessageSafety.Evaluate(New("a@b.com", "Empty", ""), "", new HashSet<string>());
        Assert.True(result.Ignore);
        Assert.Equal("EMPTY_BODY", result.Reason);
        Assert.True(result.RequiresHumanReview);
    }

    [Fact]
    public void RoutesAttachmentOnlyAndOversizedMessagesToHumanReview()
    {
        var attachmentOnly = MessageSafety.Evaluate(New("a@b.com", "Documents", "", attachments: true), "", new HashSet<string>());
        var oversized = MessageSafety.Evaluate(New("a@b.com", "Long message", new string('x', 200_001)), "", new HashSet<string>());

        Assert.Equal("ATTACHMENT_ONLY", attachmentOnly.Reason);
        Assert.True(attachmentOnly.RequiresHumanReview);
        Assert.Equal("OVERSIZED", oversized.Reason);
        Assert.True(oversized.RequiresHumanReview);
    }

    [Fact]
    public void AllowsNormalCustomerMail()
    {
        var result = MessageSafety.Evaluate(New("a@b.com", "Baggage", "What is my baggage allowance?"), "", new HashSet<string>());
        Assert.False(result.Ignore);
    }
}

public class RedactionTests
{
    [Fact]
    public void MasksValidCardNumbers()
    {
        var (text, applied) = PiiRedaction.Redact("My card is 4111 1111 1111 1111, please help.");
        Assert.True(applied);
        Assert.DoesNotContain("4111 1111 1111 1111", text);
        Assert.Contains("**** **** **** 1111", text);
    }

    [Fact]
    public void KeepsOrdinaryNumbers()
    {
        var (text, applied) = PiiRedaction.Redact("Booking reference is 12345678 and flight UL 505.");
        Assert.False(applied);
        Assert.Contains("12345678", text);
    }
}

public class StatusRuleTests
{
    [Fact]
    public void AllowsDocumentedEmailTransitions()
    {
        Assert.True(StatusRules.CanTransition(EmailProcessingStatus.Received, EmailProcessingStatus.Queued));
        Assert.True(StatusRules.CanTransition(EmailProcessingStatus.Classified, EmailProcessingStatus.AutoReplyPending));
        Assert.True(StatusRules.CanTransition(EmailProcessingStatus.Processing, EmailProcessingStatus.ManuallyHandled));
        Assert.True(StatusRules.CanTransition(EmailProcessingStatus.AutoReplyPending, EmailProcessingStatus.ManuallyHandled));
        Assert.False(StatusRules.CanTransition(EmailProcessingStatus.AutoReplied, EmailProcessingStatus.PendingHuman));
    }

    [Fact]
    public void AllowsDocumentedCaseTransitions()
    {
        Assert.True(StatusRules.CanTransition(CaseStatus.New, CaseStatus.Answered));
        Assert.True(StatusRules.CanTransition(CaseStatus.Answered, CaseStatus.Reopened));
        Assert.True(StatusRules.CanTransition(CaseStatus.AwaitingCustomer, CaseStatus.Reopened));
        Assert.True(StatusRules.CanTransition(CaseStatus.Reopened, CaseStatus.Answered));
        Assert.False(StatusRules.CanTransition(CaseStatus.Closed, CaseStatus.Reopened));
    }
}

public class HumanInspectFolderTests
{
    [Fact]
    public void RecognizesExactHumanInspectFolderId()
    {
        Assert.True(EmailProcessor.IsHumanInspectFolder("folder-id", "folder-id"));
        Assert.False(EmailProcessor.IsHumanInspectFolder("folder-id", "FOLDER-ID"));
        Assert.False(EmailProcessor.IsHumanInspectFolder("other-folder", "folder-id"));
        Assert.False(EmailProcessor.IsHumanInspectFolder(null, "folder-id"));
    }
}

public class ReplySubjectTests
{
    [Fact]
    public void AddsReferenceWithoutDuplicating()
    {
        Assert.Equal("Refund enquiry [Ref: SLK-2026-000184]", ResponseOrchestrator.BuildReplySubject("Refund enquiry", "SLK-2026-000184"));
        Assert.Equal("Refund enquiry [Ref: SLK-2026-000184]", ResponseOrchestrator.BuildReplySubject("Refund enquiry [Ref: SLK-2026-000184]", "SLK-2026-000184"));
    }
}

public class ReplyRecipientTests
{
    [Fact]
    public void ParsesStructuredJson()
    {
        var parsed = ReplyRecipients.Parse("""{"To":["a@x.lk"],"Cc":["b@x.lk","c@x.lk"],"Bcc":["d@x.lk"]}""");
        Assert.NotNull(parsed);
        Assert.Equal(["a@x.lk"], parsed.To);
        Assert.Equal(["b@x.lk", "c@x.lk"], parsed.Cc);
        Assert.Equal(["d@x.lk"], parsed.Bcc);
    }

    [Fact]
    public void TreatsLegacySemicolonListAsTo()
    {
        var parsed = ReplyRecipients.Parse("a@x.lk; b@x.lk");
        Assert.NotNull(parsed);
        Assert.Equal(["a@x.lk", "b@x.lk"], parsed.To);
        Assert.Empty(parsed.Cc);
        Assert.Empty(parsed.Bcc);
    }

    [Fact]
    public void ReturnsNullWhenEmpty()
    {
        Assert.Null(ReplyRecipients.Parse(null));
        Assert.Null(ReplyRecipients.Parse(""));
        Assert.Null(ReplyRecipients.Parse("""{"To":[],"Cc":[],"Bcc":[]}"""));
    }
}

public class ReplyTemplateTests
{
    [Fact]
    public void WrapsBodyInBrandTemplate()
    {
        var html = ResponseOrchestrator.RenderHtml(
            "<div class=\"brand\">{{BODY}}<p>Ref: {{Reference}}</p></div>",
            "Hello\r\nline 2", "SLK-2026-000184");
        Assert.Contains("Hello<br/>line 2", html);
        Assert.Contains("<p>Ref: SLK-2026-000184</p>", html);
        Assert.DoesNotContain("{{body}}", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FallsBackToPlainWrapperWithoutTemplate()
    {
        var html = ResponseOrchestrator.RenderHtml(null, "Hello", null);
        Assert.Contains("Hello", html);
        Assert.StartsWith("<html>", html);
    }
}

public class VectorMathTests
{
    [Fact]
    public void BytesRoundTripPreservesValues()
    {
        var vector = new[] { 0.25f, -1.5f, 0f, 3.1415927f };
        var restored = VectorMath.FromBytes(VectorMath.ToBytes(vector));
        Assert.Equal(vector, restored);
    }

    [Fact]
    public void CosineOfIdenticalVectorsIsOne() =>
        Assert.Equal(1d, VectorMath.Cosine(new[] { 1f, 2f, 3f }, new[] { 1f, 2f, 3f }), 6);

    [Fact]
    public void CosineOfOrthogonalVectorsIsZero() =>
        Assert.Equal(0d, VectorMath.Cosine(new[] { 1f, 0f }, new[] { 0f, 1f }), 6);

    [Fact]
    public void CosineIgnoresMagnitude() =>
        Assert.Equal(1d, VectorMath.Cosine(new[] { 1f, 1f }, new[] { 5f, 5f }), 6);

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void CosineIsZeroForEmptyZeroOrMismatchedVectors(int otherLength)
    {
        var other = Enumerable.Repeat(1f, otherLength).ToArray();
        Assert.Equal(0d, VectorMath.Cosine(new[] { 1f, 2f }, other));
        Assert.Equal(0d, VectorMath.Cosine(new[] { 0f, 0f }, new[] { 1f, 1f }));
    }

    [Theory]
    [InlineData(-0.4, 0)]
    [InlineData(0.123456, 0.1235)]
    [InlineData(1.0000001, 1)]
    public void ScoreIsClampedAndRounded(double cosine, double expected) =>
        Assert.Equal((decimal)expected, VectorMath.ToScore(cosine));
}

public class NullEmbeddingProviderTests
{
    [Fact]
    public async Task IsNotConfiguredAndReturnsNoVectors()
    {
        var provider = new NullEmbeddingProvider();
        var result = await provider.EmbedAsync(new[] { "refund" }, CancellationToken.None);
        Assert.False(provider.IsConfigured);
        Assert.Null(result.Vectors);
        Assert.Equal("NOT_CONFIGURED", result.ErrorCode);
    }
}
