using System.ComponentModel.DataAnnotations;

namespace EmailAutomation.Domain;

public abstract class VersionedEntity
{
    [ConcurrencyCheck]
    public long Version { get; set; }
}

public class EmailCategory
{
    public long Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = default!;
    [MaxLength(500)] public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public bool ReplyAllAllowed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public class KnowledgeDocument
{
    public long Id { get; set; }
    [MaxLength(300)] public string Title { get; set; } = default!;
    public int Version { get; set; }
    [MaxLength(300)] public string? SourceReference { get; set; }
    [MaxLength(200)] public string? ApprovedBy { get; set; }
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? ReviewDueDate { get; set; }
}

public class FaqQuestion
{
    public long Id { get; set; }
    public long FaqId { get; set; }
    public int Version { get; set; }
    public long CategoryId { get; set; }
    public EmailCategory Category { get; set; } = default!;
    public long? DocumentId { get; set; }
    [MaxLength(150)] public string Intent { get; set; } = default!;
    [MaxLength(1000)] public string CanonicalQuestion { get; set; } = default!;
    public string ApprovedAnswer { get; set; } = default!;
    [MaxLength(10)] public string LanguageCode { get; set; } = "en";
    /// <summary>JSON array of conditions; a non-empty value blocks automation unless present in the email.</summary>
    public string? ApplicabilityConditions { get; set; }
    /// <summary>JSON array of facts the answer depends on. Non-empty blocks automation in the initial release.</summary>
    public string? RequiredInformation { get; set; }
    /// <summary>JSON array of exclusion conditions.</summary>
    public string? ExclusionConditions { get; set; }
    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.Draft;
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public DateTime? ReviewDueDate { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(200)] public string? OwnerId { get; set; }
    [MaxLength(200)] public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<FaqExample> Examples { get; set; } = new();
}

public class FaqExample
{
    public long Id { get; set; }
    public long QuestionId { get; set; }
    public FaqQuestion Question { get; set; } = default!;
    [MaxLength(1000)] public string ExampleText { get; set; } = default!;
    [MaxLength(10)] public string LanguageCode { get; set; } = "en";
}

public class AnswerTemplate
{
    public long Id { get; set; }
    [MaxLength(40)] public string Type { get; set; } = "FAQ";
    [MaxLength(10)] public string LanguageCode { get; set; } = "en";
    public string Body { get; set; } = default!;
    public int Version { get; set; } = 1;
    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.Draft;
}

public class Case : VersionedEntity
{
    public long Id { get; set; }
    [MaxLength(20)] public string ReferenceNo { get; set; } = default!;
    [MaxLength(320)] public string? PrimaryContactEmail { get; set; }
    public long? CategoryId { get; set; }
    public EmailCategory? Category { get; set; }
    public Priority Priority { get; set; } = Priority.Normal;
    [MaxLength(10)] public string Language { get; set; } = "en";
    public CaseStatus Status { get; set; } = CaseStatus.New;
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public int ReopenCount { get; set; }
    public long? RelatedCaseId { get; set; }
    public DateTime? SlaDueAt { get; set; }
    [MaxLength(300)] public string? PossibleDuplicateOf { get; set; }
    public List<CaseHistory> History { get; set; } = new();
    public List<CaseParticipant> Participants { get; set; } = new();
    public List<Email> Emails { get; set; } = new();
    public List<CaseAssignment> Assignments { get; set; } = new();
    public List<CaseNote> Notes { get; set; } = new();
    public List<HumanEscalation> Escalations { get; set; } = new();
}

public class CaseParticipant
{
    public long Id { get; set; }
    public long CaseId { get; set; }
    public Case Case { get; set; } = default!;
    [MaxLength(320)] public string EmailAddress { get; set; } = default!;
    [MaxLength(200)] public string? DisplayName { get; set; }
    public ParticipantRole Role { get; set; }
    public AuthorisationStatus AuthorisationStatus { get; set; }
    [MaxLength(100)] public string AddedFrom { get; set; } = "email";
    [MaxLength(200)] public string? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
}

public class CaseHistory
{
    public long Id { get; set; }
    public long? CaseId { get; set; }
    public Case? Case { get; set; }
    public long? EmailId { get; set; }
    [MaxLength(30)] public string EntityType { get; set; } = "Case";
    public long EntityId { get; set; }
    [MaxLength(60)] public string EventType { get; set; } = default!;
    [MaxLength(30)] public string? PreviousStatus { get; set; }
    [MaxLength(30)] public string? NewStatus { get; set; }
    [MaxLength(30)] public string ActorType { get; set; } = "System";
    [MaxLength(200)] public string? ActorId { get; set; }
    [MaxLength(300)] public string? Reason { get; set; }
    public long? AssignmentId { get; set; }
    [MaxLength(64)] public string? CorrelationId { get; set; }
    [MaxLength(2000)] public string? Details { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class Email : VersionedEntity
{
    public long Id { get; set; }
    public long? CaseId { get; set; }
    public Case? Case { get; set; }
    public EmailDirection Direction { get; set; } = EmailDirection.In;
    [MaxLength(200)] public string MailboxKey { get; set; } = default!;
    [MaxLength(200)] public string GraphMessageId { get; set; } = default!;
    [MaxLength(200)] public string ImmutableId { get; set; } = default!;
    [MaxLength(400)] public string? InternetMessageId { get; set; }
    [MaxLength(200)] public string ConversationId { get; set; } = default!;
    [MaxLength(400)] public string? InReplyTo { get; set; }
    [MaxLength(2000)] public string? References { get; set; }
    [MaxLength(320)] public string SenderAddress { get; set; } = default!;
    [MaxLength(200)] public string? SenderName { get; set; }
    [MaxLength(2000)] public string Recipients { get; set; } = "";
    [MaxLength(500)] public string Subject { get; set; } = "";
    [MaxLength(1000)] public string? BodyReference { get; set; }
    public string? BodyText { get; set; }
    public string? UniqueText { get; set; }
    public string? AutoSubmitted { get; set; }
    public string? Precedence { get; set; }
    public string? ListId { get; set; }
    public string? AutoResponseSuppress { get; set; }
    public bool ObservationOnly { get; set; }
    public DateTime? FolderCheckedAt { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public EmailProcessingStatus ProcessingStatus { get; set; } = EmailProcessingStatus.Received;
    public DateTime? ProcessingLeaseExpiresAt { get; set; }
    [MaxLength(100)] public string? ProcessingWorkerId { get; set; }
    public int ProcessingFence { get; set; }
    public bool IsAutoGenerated { get; set; }
    [MaxLength(40)] public string? SpamVerdict { get; set; }
    public bool IsSuppressed { get; set; }
    public string? IgnoreReason { get; set; }
    [MaxLength(64)] public string? CorrelationId { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public bool HasAttachments { get; set; }
    public List<Attachment> Attachments { get; set; } = new();
    public EmailClassification? Classification { get; set; }
    public List<ProcessingAttempt> ProcessingAttempts { get; set; } = new();
}

public class Attachment
{
    public long Id { get; set; }
    public long EmailId { get; set; }
    public Email Email { get; set; } = default!;
    [MaxLength(300)] public string FileName { get; set; } = default!;
    [MaxLength(100)] public string ContentType { get; set; } = default!;
    public long Size { get; set; }
    public ScanStatus ScanStatus { get; set; } = ScanStatus.Pending;
    public bool QuarantineStatus { get; set; }
    [MaxLength(500)] public string? StorageReference { get; set; }
    public DateTime? RetentionUntil { get; set; }
}

public class EmailThread
{
    public long Id { get; set; }
    [MaxLength(200)] public string ConversationId { get; set; } = default!;
    public long CaseId { get; set; }
    public Case Case { get; set; } = default!;
    public DateTime FirstSeenAt { get; set; } = DateTime.UtcNow;
}

public class EmailClassification
{
    public long Id { get; set; }
    public long EmailId { get; set; }
    public Email Email { get; set; } = default!;
    public long? CategoryId { get; set; }
    public EmailCategory? Category { get; set; }
    [MaxLength(150)] public string Intent { get; set; } = default!;
    [MaxLength(10)] public string Language { get; set; } = default!;
    public Priority Urgency { get; set; }
    public bool MultipleIntents { get; set; }
    public bool HumanReviewSignal { get; set; }
    public bool SensitiveContent { get; set; }
    public bool RequestsTransaction { get; set; }
    public bool TravelWithinWindow { get; set; }
    public decimal ConfidenceScore { get; set; }
    public decimal LanguageConfidence { get; set; }
    [MaxLength(100)] public string ModelName { get; set; } = default!;
    [MaxLength(40)] public string PromptVersion { get; set; } = default!;
    public DateTime ClassifiedAt { get; set; } = DateTime.UtcNow;
}

public class AiProcessingLog
{
    public long Id { get; set; }
    public long? EmailId { get; set; }
    public AiOperation Operation { get; set; }
    [MaxLength(100)] public string ModelName { get; set; } = default!;
    [MaxLength(40)] public string PromptVersion { get; set; } = default!;
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public decimal EstimatedCost { get; set; }
    public int LatencyMs { get; set; }
    public AiOutcome Outcome { get; set; }
    [MaxLength(80)] public string? ErrorCode { get; set; }
    public bool RedactionApplied { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class FaqMatch
{
    public long Id { get; set; }
    public long EmailId { get; set; }
    public Email Email { get; set; } = default!;
    public long FaqId { get; set; }
    public int FaqVersion { get; set; }
    public decimal MatchScore { get; set; }
    public decimal MarginToNext { get; set; }
    public bool Accepted { get; set; }
    [MaxLength(80)] public string? FailedStep { get; set; }
    /// <summary>"Lexical" or "Embedding:&lt;model&gt;". MatchScore is on the scale of this method.</summary>
    [MaxLength(120)] public string ScoringMethod { get; set; } = "Lexical";
    /// <summary>Keyword-overlap score of the chosen FAQ, kept alongside embedding scores to compare methods in shadow mode.</summary>
    public decimal? LexicalScore { get; set; }
    /// <summary>Minimum score the decision engine must apply to MatchScore (null = use the automation rule).</summary>
    public decimal? ThresholdApplied { get; set; }
    public DateTime MatchedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Embedding of the canonical question or one example of an approved FAQ version.
/// Approved versions are immutable, so these rows are written once, when the version is approved.
/// </summary>
public class FaqEmbedding
{
    public long Id { get; set; }
    public long QuestionId { get; set; }
    [MaxLength(1000)] public string SourceText { get; set; } = default!;
    [MaxLength(100)] public string Model { get; set; } = default!;
    public int Dimensions { get; set; }
    /// <summary>Little-endian float32 values.</summary>
    public byte[] Vector { get; set; } = default!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ReplyDecision
{
    public long Id { get; set; }
    public long EmailId { get; set; }
    public Email Email { get; set; } = default!;
    public DecisionType Decision { get; set; }
    [MaxLength(80)] public string ReasonCode { get; set; } = default!;
    public string ChecksJson { get; set; } = "{}";
    [MaxLength(20)] public string PolicyVersion { get; set; } = "v1";
    public long? FaqId { get; set; }
    public int? FaqVersion { get; set; }
    public DateTime DecidedAt { get; set; } = DateTime.UtcNow;
}

public class OutgoingReply : VersionedEntity
{
    public long Id { get; set; }
    public long? CaseId { get; set; }
    public Case? Case { get; set; }
    public long? EmailId { get; set; }
    public Email? Email { get; set; }
    [MaxLength(64)] public string IdempotencyKey { get; set; } = default!;
    public ReplyType ReplyType { get; set; }
    public string Body { get; set; } = default!;
    public long? FaqId { get; set; }
    public int? FaqVersion { get; set; }
    public int? TemplateVersion { get; set; }
    [MaxLength(200)] public string? DraftMessageId { get; set; }
    [MaxLength(200)] public string? GraphSentMessageId { get; set; }
    public long? FaqQuestionId { get; set; }
    public DateTime? SendStartedAt { get; set; }
    public SendStatus SendStatus { get; set; } = SendStatus.Pending;
    public int Attempts { get; set; }
    [MaxLength(1000)] public string? ErrorMessage { get; set; }
    [MaxLength(2000)] public string? Recipients { get; set; }
    public bool ResolveAfterSend { get; set; }
    public DateTime? SentAt { get; set; }
    [MaxLength(200)] public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class HumanEscalation : VersionedEntity
{
    public long Id { get; set; }
    public long CaseId { get; set; }
    public Case Case { get; set; } = default!;
    public long? EmailId { get; set; }
    [MaxLength(100)] public string Team { get; set; } = "Customer Service";
    public Priority Priority { get; set; } = Priority.Normal;
    public EscalationStatus Status { get; set; } = EscalationStatus.Open;
    [MaxLength(60)] public string ReasonCode { get; set; } = default!;
    [MaxLength(500)] public string EscalationReason { get; set; } = default!;
    public DateTime SlaDueAt { get; set; }
    public DateTime? SlaBreachedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(200)] public string? ResolvedBy { get; set; }
    [MaxLength(60)] public string? ResolutionReason { get; set; }
}

public class CaseAssignment : VersionedEntity
{
    public long Id { get; set; }
    public long CaseId { get; set; }
    public Case Case { get; set; } = default!;
    [MaxLength(100)] public string? TeamId { get; set; }
    [MaxLength(200)] public string? AgentId { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(200)] public string? AssignedBy { get; set; }
    public DateTime? UnassignedAt { get; set; }
    [MaxLength(300)] public string? ChangeReason { get; set; }
}

public class CaseNote
{
    public long Id { get; set; }
    public long CaseId { get; set; }
    public Case Case { get; set; } = default!;
    [MaxLength(200)] public string AuthorId { get; set; } = default!;
    public string Body { get; set; } = default!;
    public bool IsInternal { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ProcessingAttempt
{
    public long Id { get; set; }
    public long EmailId { get; set; }
    public Email Email { get; set; } = default!;
    [MaxLength(40)] public string Stage { get; set; } = default!;
    public int AttemptNumber { get; set; }
    [MaxLength(40)] public string Outcome { get; set; } = default!;
    [MaxLength(80)] public string? ErrorCode { get; set; }
    [MaxLength(1000)] public string? ErrorDetail { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
}

public class OutboxMessage
{
    public long Id { get; set; }
    [MaxLength(60)] public string Type { get; set; } = default!;
    public string Payload { get; set; } = "{}";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PublishedAt { get; set; }
    public int Attempts { get; set; }
    [MaxLength(1000)] public string? LastError { get; set; }
}

public class SenderSuppression
{
    public long Id { get; set; }
    [MaxLength(320)] public string AddressOrDomain { get; set; } = default!;
    [MaxLength(300)] public string? Reason { get; set; }
    [MaxLength(200)] public string AddedBy { get; set; } = default!;
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
}

public class CustomerFeedback
{
    public long Id { get; set; }
    public long? CaseId { get; set; }
    public long? ReplyId { get; set; }
    public bool Helpful { get; set; }
    [MaxLength(1000)] public string? Comment { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}

public class OutlookFolder
{
    public long Id { get; set; }
    [MaxLength(100)] public string FolderName { get; set; } = default!;
    [MaxLength(200)] public string? GraphFolderId { get; set; }
    [MaxLength(40)] public string Purpose { get; set; } = default!;
    public bool IsActive { get; set; } = true;
}

public class AutomationRule : VersionedEntity
{
    public long Id { get; set; }
    public long? CategoryId { get; set; }
    public EmailCategory? Category { get; set; }
    public long? QuestionId { get; set; }
    [MaxLength(10)] public string LanguageCode { get; set; } = "en";
    public bool AutoReplyEnabled { get; set; }
    public decimal MinClassificationConfidence { get; set; } = 0.90m;
    public decimal MinMatchScore { get; set; } = 0.80m;
    public AutomationMode Mode { get; set; } = AutomationMode.Shadow;
    public DateTime? EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    [MaxLength(200)] public string? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class SystemSetting
{
    [MaxLength(100)] public string Key { get; set; } = default!;
    [MaxLength(2000)] public string Value { get; set; } = default!;
    [MaxLength(200)] public string? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class ReferenceCounter : VersionedEntity
{
    public int Year { get; set; }
    public long LastValue { get; set; }
}

public class WebhookSubscription
{
    public long Id { get; set; }
    [MaxLength(200)] public string? GraphSubscriptionId { get; set; }
    [MaxLength(200)] public string Resource { get; set; } = default!;
    public DateTime ExpiresAt { get; set; }
    [MaxLength(40)] public string Status { get; set; } = "Active";
    public DateTime? LastRenewedAt { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    [MaxLength(200)] public string? ActorId { get; set; }
    [MaxLength(100)] public string Action { get; set; } = default!;
    [MaxLength(40)] public string EntityType { get; set; } = default!;
    public long EntityId { get; set; }
    [MaxLength(1000)] public string? PreviousValue { get; set; }
    [MaxLength(1000)] public string? NewValue { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? CorrelationId { get; set; }
    [MaxLength(1000)] public string? Details { get; set; }
}

public class InboxMessage
{
    [MaxLength(200)] public string MessageId { get; set; } = default!;
    [MaxLength(100)] public string Handler { get; set; } = default!;
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}

public class EscalationRoutingRule
{
    public long Id { get; set; }
    public long? CategoryId { get; set; }
    [MaxLength(10)] public string? LanguageCode { get; set; }
    public Priority? Priority { get; set; }
    [MaxLength(60)] public string? SenderType { get; set; }
    [MaxLength(100)] public string TeamId { get; set; } = "Customer Service";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class OutlookSyncAction
{
    public long Id { get; set; }
    public long EmailId { get; set; }
    public Email Email { get; set; } = default!;
    public SyncActionType ActionType { get; set; }
    [MaxLength(100)] public string? FolderName { get; set; }
    [MaxLength(60)] public string? Category { get; set; }
    public SyncStatus Status { get; set; } = SyncStatus.Pending;
    public int Attempts { get; set; }
    [MaxLength(1000)] public string? LastError { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
