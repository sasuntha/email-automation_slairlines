SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   01_tables.sql — tables, keys, foreign keys, indexes (EF Core parity)
   Generated from src/EmailAutomation.Api/Data/Migrations/20261201142533_InitialCreate.cs.
   Safe to re-run: every statement is guarded. SQL Server 2019+ recommended.
   ============================================================================ */

/* Ensure the database collation is case-insensitive (SQL_Latin1_General_CP1_CI_AS
   or the organisation standard) before running these scripts. Email addresses are
   compared case-insensitively by the application. */

/* AiProcessingLogs: AI service layer call log: tokens, latency, outcome and estimated cost per operation (design §15.6). */
IF OBJECT_ID(N'dbo.AiProcessingLogs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AiProcessingLogs (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [EmailId] bigint NULL,
    [Operation] nvarchar(40) NOT NULL,
    [ModelName] nvarchar(100) NOT NULL,
    [PromptVersion] nvarchar(40) NOT NULL,
    [InputTokens] int NOT NULL,
    [OutputTokens] int NOT NULL,
    [EstimatedCost] decimal(18,4) NOT NULL,
    [LatencyMs] int NOT NULL,
    [Outcome] nvarchar(40) NOT NULL,
    [ErrorCode] nvarchar(80) NULL,
    [RedactionApplied] bit NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_AiProcessingLogs] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* AnswerTemplates: Approved message templates (FAQ, acknowledgement, request-more-information) per language (design §7.9, 6.6). */
IF OBJECT_ID(N'dbo.AnswerTemplates', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AnswerTemplates (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [Type] nvarchar(40) NOT NULL,
    [LanguageCode] nvarchar(10) NOT NULL,
    [Body] nvarchar(max) NOT NULL,
    [Version] int NOT NULL,
    [ApprovalStatus] nvarchar(40) NOT NULL,
    CONSTRAINT [PK_AnswerTemplates] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* AuditLogs: Security and administrative events only; lifecycle events live in CaseHistory (design §14.8). */
IF OBJECT_ID(N'dbo.AuditLogs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AuditLogs (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [ActorId] nvarchar(200) NULL,
    [Action] nvarchar(100) NOT NULL,
    [EntityType] nvarchar(40) NOT NULL,
    [EntityId] bigint NOT NULL,
    [PreviousValue] nvarchar(1000) NULL,
    [NewValue] nvarchar(1000) NULL,
    [Timestamp] datetime2 NOT NULL,
    [CorrelationId] nvarchar(64) NULL,
    [Details] nvarchar(1000) NULL,
    CONSTRAINT [PK_AuditLogs] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* Categories: Email categories; ReplyAllAllowed defaults off (design §7.2, 12.2). */
IF OBJECT_ID(N'dbo.Categories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Categories (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [Name] nvarchar(100) NOT NULL,
    [Description] nvarchar(500) NULL,
    [IsActive] bit NOT NULL,
    [ReplyAllAllowed] bit NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NULL,
    CONSTRAINT [PK_Categories] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* CustomerFeedback: Was-this-helpful feedback captured against replies (design §5.6). */
IF OBJECT_ID(N'dbo.CustomerFeedback', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerFeedback (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NULL,
    [ReplyId] bigint NULL,
    [Helpful] bit NOT NULL,
    [Comment] nvarchar(1000) NULL,
    [ReceivedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_CustomerFeedback] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* EscalationRoutingRules: Ordered team-routing rules; the first match wins and the default team catches the rest (design §5.7). */
IF OBJECT_ID(N'dbo.EscalationRoutingRules', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EscalationRoutingRules (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CategoryId] bigint NULL,
    [LanguageCode] nvarchar(10) NULL,
    [Priority] nvarchar(40) NULL,
    [SenderType] nvarchar(60) NULL,
    [TeamId] nvarchar(100) NOT NULL,
    [SortOrder] int NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_EscalationRoutingRules] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* InboxMessages: Consumer-side dedupe: a queue MessageId is processed once per handler (design §14.4). */
IF OBJECT_ID(N'dbo.InboxMessages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.InboxMessages (
    [MessageId] nvarchar(200) NOT NULL,
    [Handler] nvarchar(100) NOT NULL,
    [ProcessedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_InboxMessages] PRIMARY KEY CLUSTERED ([MessageId], [Handler])
    );
END
GO

/* KnowledgeDocuments: Source policy documents behind FAQ answers (design §11). */
IF OBJECT_ID(N'dbo.KnowledgeDocuments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.KnowledgeDocuments (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [Title] nvarchar(300) NOT NULL,
    [Version] int NOT NULL,
    [SourceReference] nvarchar(300) NULL,
    [ApprovedBy] nvarchar(200) NULL,
    [EffectiveFrom] datetime2 NULL,
    [ReviewDueDate] datetime2 NULL,
    CONSTRAINT [PK_KnowledgeDocuments] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* OutboxMessages: Transactional outbox; written in the same transaction as the data change (design §11.1, 14.4). */
IF OBJECT_ID(N'dbo.OutboxMessages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OutboxMessages (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [Type] nvarchar(60) NOT NULL,
    [Payload] nvarchar(max) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    [PublishedAt] datetime2 NULL,
    [Attempts] int NOT NULL,
    [LastError] nvarchar(1000) NULL,
    CONSTRAINT [PK_OutboxMessages] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* OutlookFolders: Operational folder mapping; folder location never defines processing status (design §5.4). */
IF OBJECT_ID(N'dbo.OutlookFolders', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OutlookFolders (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [FolderName] nvarchar(100) NOT NULL,
    [GraphFolderId] nvarchar(200) NULL,
    [Purpose] nvarchar(40) NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_OutlookFolders] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* ReferenceCounters: Atomic per-year counter behind SLK-YYYY-NNNNNN reference numbers (design §6.2). */
IF OBJECT_ID(N'dbo.ReferenceCounters', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ReferenceCounters (
    [Year] int NOT NULL,
    [LastValue] bigint NOT NULL,
    [Version] bigint NOT NULL,
    CONSTRAINT [PK_ReferenceCounters] PRIMARY KEY CLUSTERED ([Year])
    );
END
GO

/* SenderSuppressions: Blocked senders and domains managed from the portal (design §5.5). */
IF OBJECT_ID(N'dbo.SenderSuppressions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SenderSuppressions (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [AddressOrDomain] nvarchar(320) NOT NULL,
    [Reason] nvarchar(300) NULL,
    [AddedBy] nvarchar(200) NOT NULL,
    [AddedAt] datetime2 NOT NULL,
    [ExpiresAt] datetime2 NULL,
    CONSTRAINT [PK_SenderSuppressions] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* SystemSettings: Runtime settings: kill switch, mode, SLA minutes, reply limits, retention, budget caps. */
IF OBJECT_ID(N'dbo.SystemSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SystemSettings (
    [Key] nvarchar(100) NOT NULL,
    [Value] nvarchar(2000) NOT NULL,
    [UpdatedBy] nvarchar(200) NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_SystemSettings] PRIMARY KEY CLUSTERED ([Key])
    );
END
GO

/* WebhookSubscriptions: Graph subscription lifecycle state; renew before expiry (design §8.7). */
IF OBJECT_ID(N'dbo.WebhookSubscriptions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WebhookSubscriptions (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [GraphSubscriptionId] nvarchar(200) NULL,
    [Resource] nvarchar(200) NOT NULL,
    [ExpiresAt] datetime2 NOT NULL,
    [Status] nvarchar(40) NOT NULL,
    [LastRenewedAt] datetime2 NULL,
    CONSTRAINT [PK_WebhookSubscriptions] PRIMARY KEY CLUSTERED ([Id])
    );
END
GO

/* AutomationRules: Per category/language automation switch and the two thresholds that must both pass (design §7.14). */
IF OBJECT_ID(N'dbo.AutomationRules', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AutomationRules (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CategoryId] bigint NULL,
    [QuestionId] bigint NULL,
    [LanguageCode] nvarchar(10) NOT NULL,
    [AutoReplyEnabled] bit NOT NULL,
    [MinClassificationConfidence] decimal(18,4) NOT NULL,
    [MinMatchScore] decimal(18,4) NOT NULL,
    [Mode] nvarchar(40) NOT NULL,
    [EffectiveFrom] datetime2 NULL,
    [EffectiveTo] datetime2 NULL,
    [UpdatedBy] nvarchar(200) NULL,
    [UpdatedAt] datetime2 NOT NULL,
    [Version] bigint NOT NULL,
    CONSTRAINT [PK_AutomationRules] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_AutomationRules_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES dbo.Categories ([Id])
    );
END
GO

/* Cases: One row per customer issue; ReferenceNo is the only customer-facing identifier (design §6). */
IF OBJECT_ID(N'dbo.Cases', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Cases (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [ReferenceNo] nvarchar(20) NOT NULL,
    [PrimaryContactEmail] nvarchar(320) NULL,
    [CategoryId] bigint NULL,
    [Priority] nvarchar(40) NOT NULL,
    [Language] nvarchar(10) NOT NULL,
    [Status] nvarchar(40) NOT NULL,
    [OpenedAt] datetime2 NOT NULL,
    [ResolvedAt] datetime2 NULL,
    [ReopenCount] int NOT NULL,
    [RelatedCaseId] bigint NULL,
    [SlaDueAt] datetime2 NULL,
    [PossibleDuplicateOf] nvarchar(300) NULL,
    [Version] bigint NOT NULL,
    CONSTRAINT [PK_Cases] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_Cases_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES dbo.Categories ([Id])
    );
END
GO

/* FaqQuestions: Immutable FAQ versions; approved rows are never edited in place (design §7.14). */
IF OBJECT_ID(N'dbo.FaqQuestions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FaqQuestions (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [FaqId] bigint NOT NULL,
    [Version] int NOT NULL,
    [CategoryId] bigint NOT NULL,
    [DocumentId] bigint NULL,
    [Intent] nvarchar(150) NOT NULL,
    [CanonicalQuestion] nvarchar(1000) NOT NULL,
    [ApprovedAnswer] nvarchar(max) NOT NULL,
    [LanguageCode] nvarchar(10) NOT NULL,
    [ApplicabilityConditions] nvarchar(max) NULL,
    [RequiredInformation] nvarchar(max) NULL,
    [ExclusionConditions] nvarchar(max) NULL,
    [ApprovalStatus] nvarchar(40) NOT NULL,
    [EffectiveFrom] datetime2 NULL,
    [EffectiveTo] datetime2 NULL,
    [ReviewDueDate] datetime2 NULL,
    [IsActive] bit NOT NULL,
    [OwnerId] nvarchar(200) NULL,
    [CreatedBy] nvarchar(200) NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_FaqQuestions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_FaqQuestions_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES dbo.Categories ([Id]) ON DELETE CASCADE
    );
END
GO

/* CaseAssignments: Assignment rows, never overwritten; one active row per case (filtered unique index, design §5.8). */
IF OBJECT_ID(N'dbo.CaseAssignments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CaseAssignments (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NOT NULL,
    [TeamId] nvarchar(100) NULL,
    [AgentId] nvarchar(200) NULL,
    [AssignedAt] datetime2 NOT NULL,
    [AssignedBy] nvarchar(200) NULL,
    [UnassignedAt] datetime2 NULL,
    [ChangeReason] nvarchar(300) NULL,
    [Version] bigint NOT NULL,
    CONSTRAINT [PK_CaseAssignments] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_CaseAssignments_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id]) ON DELETE CASCADE
    );
END
GO

/* CaseHistory: Authoritative lifecycle record: status changes, assignments, AI/policy decisions, merge/split, human actions (design §14.8). */
IF OBJECT_ID(N'dbo.CaseHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CaseHistory (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NULL,
    [EmailId] bigint NULL,
    [EntityType] nvarchar(30) NOT NULL,
    [EntityId] bigint NOT NULL,
    [EventType] nvarchar(60) NOT NULL,
    [PreviousStatus] nvarchar(30) NULL,
    [NewStatus] nvarchar(30) NULL,
    [ActorType] nvarchar(30) NOT NULL,
    [ActorId] nvarchar(200) NULL,
    [Reason] nvarchar(300) NULL,
    [AssignmentId] bigint NULL,
    [CorrelationId] nvarchar(64) NULL,
    [Details] nvarchar(2000) NULL,
    [Timestamp] datetime2 NOT NULL,
    CONSTRAINT [PK_CaseHistory] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_CaseHistory_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id])
    );
END
GO

/* CaseNotes: Internal (never emailed) and customer-visible case notes (design §5.8). */
IF OBJECT_ID(N'dbo.CaseNotes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CaseNotes (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NOT NULL,
    [AuthorId] nvarchar(200) NOT NULL,
    [Body] nvarchar(max) NOT NULL,
    [IsInternal] bit NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_CaseNotes] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_CaseNotes_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id]) ON DELETE CASCADE
    );
END
GO

/* CaseParticipants: Every address linked to a case with role and authorisation status; a reference alone never grants access (design §6.7). */
IF OBJECT_ID(N'dbo.CaseParticipants', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CaseParticipants (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NOT NULL,
    [EmailAddress] nvarchar(320) NOT NULL,
    [DisplayName] nvarchar(200) NULL,
    [Role] nvarchar(40) NOT NULL,
    [AuthorisationStatus] nvarchar(40) NOT NULL,
    [AddedFrom] nvarchar(100) NOT NULL,
    [VerifiedBy] nvarchar(200) NULL,
    [VerifiedAt] datetime2 NULL,
    CONSTRAINT [PK_CaseParticipants] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_CaseParticipants_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id]) ON DELETE CASCADE
    );
END
GO

/* Emails: One row per message, in and out; unique immutable identifiers prevent duplicate ingestion (design §5.1, 11.2). */
IF OBJECT_ID(N'dbo.Emails', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Emails (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NULL,
    [Direction] nvarchar(40) NOT NULL,
    [MailboxKey] nvarchar(200) NOT NULL,
    [GraphMessageId] nvarchar(200) NOT NULL,
    [ImmutableId] nvarchar(200) NOT NULL,
    [InternetMessageId] nvarchar(400) NULL,
    [ConversationId] nvarchar(200) NOT NULL,
    [InReplyTo] nvarchar(400) NULL,
    [References] nvarchar(2000) NULL,
    [SenderAddress] nvarchar(320) NOT NULL,
    [SenderName] nvarchar(200) NULL,
    [Recipients] nvarchar(2000) NOT NULL,
    [Subject] nvarchar(500) NOT NULL,
    [BodyReference] nvarchar(1000) NULL,
    [BodyText] nvarchar(max) NULL,
    [ReceivedAt] datetime2 NOT NULL,
    [ProcessingStatus] nvarchar(40) NOT NULL,
    [ProcessingLeaseExpiresAt] datetime2 NULL,
    [ProcessingWorkerId] nvarchar(100) NULL,
    [ProcessingFence] int NOT NULL,
    [IsAutoGenerated] bit NOT NULL,
    [SpamVerdict] nvarchar(40) NULL,
    [IsSuppressed] bit NOT NULL,
    [IgnoreReason] nvarchar(max) NULL,
    [CorrelationId] nvarchar(64) NULL,
    [Attempts] int NOT NULL,
    [LastError] nvarchar(max) NULL,
    [HasAttachments] bit NOT NULL,
    [Version] bigint NOT NULL,
    CONSTRAINT [PK_Emails] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_Emails_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id])
    );
END
GO

/* EmailThreads: Mapping between Outlook conversation IDs and cases (design §6.3). */
IF OBJECT_ID(N'dbo.EmailThreads', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmailThreads (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [ConversationId] nvarchar(200) NOT NULL,
    [CaseId] bigint NOT NULL,
    [FirstSeenAt] datetime2 NOT NULL,
    CONSTRAINT [PK_EmailThreads] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_EmailThreads_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id]) ON DELETE CASCADE
    );
END
GO

/* HumanEscalations: Human queue item with priority, reason, SLA due time and breach tracking (design §5.7, 5.8). */
IF OBJECT_ID(N'dbo.HumanEscalations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.HumanEscalations (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NOT NULL,
    [EmailId] bigint NULL,
    [Team] nvarchar(100) NOT NULL,
    [Priority] nvarchar(40) NOT NULL,
    [Status] nvarchar(40) NOT NULL,
    [ReasonCode] nvarchar(60) NOT NULL,
    [EscalationReason] nvarchar(500) NOT NULL,
    [SlaDueAt] datetime2 NOT NULL,
    [SlaBreachedAt] datetime2 NULL,
    [CreatedAt] datetime2 NOT NULL,
    [ResolvedAt] datetime2 NULL,
    [ResolvedBy] nvarchar(200) NULL,
    [ResolutionReason] nvarchar(60) NULL,
    [Version] bigint NOT NULL,
    CONSTRAINT [PK_HumanEscalations] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_HumanEscalations_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id])
    );
END
GO

/* FaqExamples: Alternative phrasings used by deterministic FAQ matching (design §7.5). */
IF OBJECT_ID(N'dbo.FaqExamples', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FaqExamples (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [QuestionId] bigint NOT NULL,
    [ExampleText] nvarchar(1000) NOT NULL,
    [LanguageCode] nvarchar(10) NOT NULL,
    CONSTRAINT [PK_FaqExamples] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_FaqExamples_FaqQuestions_QuestionId] FOREIGN KEY ([QuestionId]) REFERENCES dbo.FaqQuestions ([Id]) ON DELETE CASCADE
    );
END
GO

/* Attachments: Attachment metadata and scan lifecycle; file content lives in object storage (design §13.6). */
IF OBJECT_ID(N'dbo.Attachments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Attachments (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [EmailId] bigint NOT NULL,
    [FileName] nvarchar(300) NOT NULL,
    [ContentType] nvarchar(100) NOT NULL,
    [Size] bigint NOT NULL,
    [ScanStatus] nvarchar(40) NOT NULL,
    [QuarantineStatus] bit NOT NULL,
    [StorageReference] nvarchar(500) NULL,
    [RetentionUntil] datetime2 NULL,
    CONSTRAINT [PK_Attachments] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_Attachments_Emails_EmailId] FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id]) ON DELETE CASCADE
    );
END
GO

/* EmailClassifications: Stage 1 classifier output; one row per email (design §7.3). */
IF OBJECT_ID(N'dbo.EmailClassifications', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmailClassifications (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [EmailId] bigint NOT NULL,
    [CategoryId] bigint NULL,
    [Intent] nvarchar(150) NOT NULL,
    [Language] nvarchar(10) NOT NULL,
    [Urgency] nvarchar(40) NOT NULL,
    [MultipleIntents] bit NOT NULL,
    [HumanReviewSignal] bit NOT NULL,
    [SensitiveContent] bit NOT NULL,
    [RequestsTransaction] bit NOT NULL,
    [TravelWithinWindow] bit NOT NULL,
    [ConfidenceScore] decimal(18,4) NOT NULL,
    [LanguageConfidence] decimal(18,4) NOT NULL,
    [ModelName] nvarchar(100) NOT NULL,
    [PromptVersion] nvarchar(40) NOT NULL,
    [ClassifiedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_EmailClassifications] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_EmailClassifications_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES dbo.Categories ([Id]),
    CONSTRAINT [FK_EmailClassifications_Emails_EmailId] FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id]) ON DELETE CASCADE
    );
END
GO

/* FaqMatches: Stage 2 match result with score and margin, stored separately from classification confidence (design §7.14). */
IF OBJECT_ID(N'dbo.FaqMatches', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FaqMatches (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [EmailId] bigint NOT NULL,
    [FaqId] bigint NOT NULL,
    [FaqVersion] int NOT NULL,
    [MatchScore] decimal(18,4) NOT NULL,
    [MarginToNext] decimal(18,4) NOT NULL,
    [Accepted] bit NOT NULL,
    [FailedStep] nvarchar(80) NULL,
    [MatchedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_FaqMatches] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_FaqMatches_Emails_EmailId] FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id]) ON DELETE CASCADE
    );
END
GO

/* OutgoingReplies: Reply send intent and outcome; idempotency key prevents double sends (design §8.5). */
IF OBJECT_ID(N'dbo.OutgoingReplies', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OutgoingReplies (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [CaseId] bigint NULL,
    [EmailId] bigint NULL,
    [IdempotencyKey] nvarchar(64) NOT NULL,
    [ReplyType] nvarchar(40) NOT NULL,
    [Body] nvarchar(max) NOT NULL,
    [FaqId] bigint NULL,
    [FaqVersion] int NULL,
    [TemplateVersion] int NULL,
    [DraftMessageId] nvarchar(200) NULL,
    [GraphSentMessageId] nvarchar(200) NULL,
    [SendStatus] nvarchar(40) NOT NULL,
    [Attempts] int NOT NULL,
    [ErrorMessage] nvarchar(1000) NULL,
    [Recipients] nvarchar(2000) NULL,
    [ResolveAfterSend] bit NOT NULL,
    [SentAt] datetime2 NULL,
    [CreatedBy] nvarchar(200) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [Version] bigint NOT NULL,
    CONSTRAINT [PK_OutgoingReplies] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_OutgoingReplies_Cases_CaseId] FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id]),
    CONSTRAINT [FK_OutgoingReplies_Emails_EmailId] FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id])
    );
END
GO

/* OutlookSyncActions: Folder/category/read-state actions with their own retry state (design §14.6). */
IF OBJECT_ID(N'dbo.OutlookSyncActions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OutlookSyncActions (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [EmailId] bigint NOT NULL,
    [ActionType] nvarchar(40) NOT NULL,
    [FolderName] nvarchar(100) NULL,
    [Category] nvarchar(60) NULL,
    [Status] nvarchar(40) NOT NULL,
    [Attempts] int NOT NULL,
    [LastError] nvarchar(1000) NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_OutlookSyncActions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_OutlookSyncActions_Emails_EmailId] FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id]) ON DELETE CASCADE
    );
END
GO

/* ProcessingAttempts: Per-stage processing attempts for observability and dead-letter triage (design §14.4). */
IF OBJECT_ID(N'dbo.ProcessingAttempts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProcessingAttempts (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [EmailId] bigint NOT NULL,
    [Stage] nvarchar(40) NOT NULL,
    [AttemptNumber] int NOT NULL,
    [Outcome] nvarchar(40) NOT NULL,
    [ErrorCode] nvarchar(80) NULL,
    [ErrorDetail] nvarchar(1000) NULL,
    [StartedAt] datetime2 NOT NULL,
    [CompletedAt] datetime2 NULL,
    CONSTRAINT [PK_ProcessingAttempts] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_ProcessingAttempts_Emails_EmailId] FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id]) ON DELETE CASCADE
    );
END
GO

/* ReplyDecisions: Automatic-send decision record with every check that passed or failed (design §7.15). */
IF OBJECT_ID(N'dbo.ReplyDecisions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ReplyDecisions (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [EmailId] bigint NOT NULL,
    [Decision] nvarchar(40) NOT NULL,
    [ReasonCode] nvarchar(80) NOT NULL,
    [ChecksJson] nvarchar(max) NOT NULL,
    [PolicyVersion] nvarchar(20) NOT NULL,
    [FaqId] bigint NULL,
    [FaqVersion] int NULL,
    [DecidedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_ReplyDecisions] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_ReplyDecisions_Emails_EmailId] FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id]) ON DELETE CASCADE
    );
END
GO


IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Attachments_EmailId' AND object_id = OBJECT_ID(N'dbo.Attachments'))
    CREATE NONCLUSTERED INDEX [IX_Attachments_EmailId] ON dbo.Attachments ([EmailId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditLogs_EntityType_EntityId_Timestamp' AND object_id = OBJECT_ID(N'dbo.AuditLogs'))
    CREATE NONCLUSTERED INDEX [IX_AuditLogs_EntityType_EntityId_Timestamp] ON dbo.AuditLogs ([EntityType] ASC, [EntityId] ASC, [Timestamp] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AutomationRules_CategoryId_LanguageCode' AND object_id = OBJECT_ID(N'dbo.AutomationRules'))
    CREATE NONCLUSTERED INDEX [IX_AutomationRules_CategoryId_LanguageCode] ON dbo.AutomationRules ([CategoryId] ASC, [LanguageCode] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AutomationRules_QuestionId' AND object_id = OBJECT_ID(N'dbo.AutomationRules'))
    CREATE NONCLUSTERED INDEX [IX_AutomationRules_QuestionId] ON dbo.AutomationRules ([QuestionId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseAssignments_AgentId_UnassignedAt' AND object_id = OBJECT_ID(N'dbo.CaseAssignments'))
    CREATE NONCLUSTERED INDEX [IX_CaseAssignments_AgentId_UnassignedAt] ON dbo.CaseAssignments ([AgentId] ASC, [UnassignedAt] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseAssignments_CaseId' AND object_id = OBJECT_ID(N'dbo.CaseAssignments'))
    CREATE NONCLUSTERED INDEX [IX_CaseAssignments_CaseId] ON dbo.CaseAssignments ([CaseId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseHistory_CaseId_Timestamp' AND object_id = OBJECT_ID(N'dbo.CaseHistory'))
    CREATE NONCLUSTERED INDEX [IX_CaseHistory_CaseId_Timestamp] ON dbo.CaseHistory ([CaseId] ASC, [Timestamp] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseHistory_CorrelationId' AND object_id = OBJECT_ID(N'dbo.CaseHistory'))
    CREATE NONCLUSTERED INDEX [IX_CaseHistory_CorrelationId] ON dbo.CaseHistory ([CorrelationId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseNotes_CaseId' AND object_id = OBJECT_ID(N'dbo.CaseNotes'))
    CREATE NONCLUSTERED INDEX [IX_CaseNotes_CaseId] ON dbo.CaseNotes ([CaseId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseParticipants_CaseId' AND object_id = OBJECT_ID(N'dbo.CaseParticipants'))
    CREATE NONCLUSTERED INDEX [IX_CaseParticipants_CaseId] ON dbo.CaseParticipants ([CaseId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseParticipants_EmailAddress' AND object_id = OBJECT_ID(N'dbo.CaseParticipants'))
    CREATE NONCLUSTERED INDEX [IX_CaseParticipants_EmailAddress] ON dbo.CaseParticipants ([EmailAddress] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cases_CategoryId' AND object_id = OBJECT_ID(N'dbo.Cases'))
    CREATE NONCLUSTERED INDEX [IX_Cases_CategoryId] ON dbo.Cases ([CategoryId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cases_PrimaryContactEmail' AND object_id = OBJECT_ID(N'dbo.Cases'))
    CREATE NONCLUSTERED INDEX [IX_Cases_PrimaryContactEmail] ON dbo.Cases ([PrimaryContactEmail] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cases_ReferenceNo' AND object_id = OBJECT_ID(N'dbo.Cases'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_Cases_ReferenceNo] ON dbo.Cases ([ReferenceNo] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cases_Status_Priority_SlaDueAt' AND object_id = OBJECT_ID(N'dbo.Cases'))
    CREATE NONCLUSTERED INDEX [IX_Cases_Status_Priority_SlaDueAt] ON dbo.Cases ([Status] ASC, [Priority] ASC, [SlaDueAt] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Categories_Name' AND object_id = OBJECT_ID(N'dbo.Categories'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_Categories_Name] ON dbo.Categories ([Name] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CustomerFeedback_ReplyId' AND object_id = OBJECT_ID(N'dbo.CustomerFeedback'))
    CREATE NONCLUSTERED INDEX [IX_CustomerFeedback_ReplyId] ON dbo.CustomerFeedback ([ReplyId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EmailClassifications_CategoryId' AND object_id = OBJECT_ID(N'dbo.EmailClassifications'))
    CREATE NONCLUSTERED INDEX [IX_EmailClassifications_CategoryId] ON dbo.EmailClassifications ([CategoryId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EmailClassifications_EmailId' AND object_id = OBJECT_ID(N'dbo.EmailClassifications'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_EmailClassifications_EmailId] ON dbo.EmailClassifications ([EmailId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_CaseId' AND object_id = OBJECT_ID(N'dbo.Emails'))
    CREATE NONCLUSTERED INDEX [IX_Emails_CaseId] ON dbo.Emails ([CaseId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_ConversationId' AND object_id = OBJECT_ID(N'dbo.Emails'))
    CREATE NONCLUSTERED INDEX [IX_Emails_ConversationId] ON dbo.Emails ([ConversationId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_InternetMessageId' AND object_id = OBJECT_ID(N'dbo.Emails'))
    CREATE NONCLUSTERED INDEX [IX_Emails_InternetMessageId] ON dbo.Emails ([InternetMessageId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_MailboxKey_GraphMessageId' AND object_id = OBJECT_ID(N'dbo.Emails'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_Emails_MailboxKey_GraphMessageId] ON dbo.Emails ([MailboxKey] ASC, [GraphMessageId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_MailboxKey_ImmutableId' AND object_id = OBJECT_ID(N'dbo.Emails'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_Emails_MailboxKey_ImmutableId] ON dbo.Emails ([MailboxKey] ASC, [ImmutableId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_ProcessingStatus_ProcessingLeaseExpiresAt' AND object_id = OBJECT_ID(N'dbo.Emails'))
    CREATE NONCLUSTERED INDEX [IX_Emails_ProcessingStatus_ProcessingLeaseExpiresAt] ON dbo.Emails ([ProcessingStatus] ASC, [ProcessingLeaseExpiresAt] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_ReceivedAt' AND object_id = OBJECT_ID(N'dbo.Emails'))
    CREATE NONCLUSTERED INDEX [IX_Emails_ReceivedAt] ON dbo.Emails ([ReceivedAt] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EmailThreads_CaseId' AND object_id = OBJECT_ID(N'dbo.EmailThreads'))
    CREATE NONCLUSTERED INDEX [IX_EmailThreads_CaseId] ON dbo.EmailThreads ([CaseId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EmailThreads_ConversationId' AND object_id = OBJECT_ID(N'dbo.EmailThreads'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_EmailThreads_ConversationId] ON dbo.EmailThreads ([ConversationId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FaqExamples_QuestionId_LanguageCode' AND object_id = OBJECT_ID(N'dbo.FaqExamples'))
    CREATE NONCLUSTERED INDEX [IX_FaqExamples_QuestionId_LanguageCode] ON dbo.FaqExamples ([QuestionId] ASC, [LanguageCode] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FaqMatches_EmailId' AND object_id = OBJECT_ID(N'dbo.FaqMatches'))
    CREATE NONCLUSTERED INDEX [IX_FaqMatches_EmailId] ON dbo.FaqMatches ([EmailId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FaqQuestions_CategoryId_LanguageCode_IsActive' AND object_id = OBJECT_ID(N'dbo.FaqQuestions'))
    CREATE NONCLUSTERED INDEX [IX_FaqQuestions_CategoryId_LanguageCode_IsActive] ON dbo.FaqQuestions ([CategoryId] ASC, [LanguageCode] ASC, [IsActive] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FaqQuestions_FaqId_Version_LanguageCode' AND object_id = OBJECT_ID(N'dbo.FaqQuestions'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_FaqQuestions_FaqId_Version_LanguageCode] ON dbo.FaqQuestions ([FaqId] ASC, [Version] ASC, [LanguageCode] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HumanEscalations_CaseId' AND object_id = OBJECT_ID(N'dbo.HumanEscalations'))
    CREATE NONCLUSTERED INDEX [IX_HumanEscalations_CaseId] ON dbo.HumanEscalations ([CaseId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HumanEscalations_EmailId' AND object_id = OBJECT_ID(N'dbo.HumanEscalations'))
    CREATE NONCLUSTERED INDEX [IX_HumanEscalations_EmailId] ON dbo.HumanEscalations ([EmailId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HumanEscalations_Team_Status_Priority_SlaDueAt' AND object_id = OBJECT_ID(N'dbo.HumanEscalations'))
    CREATE NONCLUSTERED INDEX [IX_HumanEscalations_Team_Status_Priority_SlaDueAt] ON dbo.HumanEscalations ([Team] ASC, [Status] ASC, [Priority] ASC, [SlaDueAt] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutboxMessages_PublishedAt_CreatedAt' AND object_id = OBJECT_ID(N'dbo.OutboxMessages'))
    CREATE NONCLUSTERED INDEX [IX_OutboxMessages_PublishedAt_CreatedAt] ON dbo.OutboxMessages ([PublishedAt] ASC, [CreatedAt] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutgoingReplies_CaseId' AND object_id = OBJECT_ID(N'dbo.OutgoingReplies'))
    CREATE NONCLUSTERED INDEX [IX_OutgoingReplies_CaseId] ON dbo.OutgoingReplies ([CaseId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutgoingReplies_EmailId' AND object_id = OBJECT_ID(N'dbo.OutgoingReplies'))
    CREATE NONCLUSTERED INDEX [IX_OutgoingReplies_EmailId] ON dbo.OutgoingReplies ([EmailId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutgoingReplies_IdempotencyKey' AND object_id = OBJECT_ID(N'dbo.OutgoingReplies'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_OutgoingReplies_IdempotencyKey] ON dbo.OutgoingReplies ([IdempotencyKey] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutgoingReplies_SendStatus' AND object_id = OBJECT_ID(N'dbo.OutgoingReplies'))
    CREATE NONCLUSTERED INDEX [IX_OutgoingReplies_SendStatus] ON dbo.OutgoingReplies ([SendStatus] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutlookFolders_Purpose' AND object_id = OBJECT_ID(N'dbo.OutlookFolders'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_OutlookFolders_Purpose] ON dbo.OutlookFolders ([Purpose] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutlookSyncActions_EmailId_Status' AND object_id = OBJECT_ID(N'dbo.OutlookSyncActions'))
    CREATE NONCLUSTERED INDEX [IX_OutlookSyncActions_EmailId_Status] ON dbo.OutlookSyncActions ([EmailId] ASC, [Status] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProcessingAttempts_EmailId' AND object_id = OBJECT_ID(N'dbo.ProcessingAttempts'))
    CREATE NONCLUSTERED INDEX [IX_ProcessingAttempts_EmailId] ON dbo.ProcessingAttempts ([EmailId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReplyDecisions_EmailId' AND object_id = OBJECT_ID(N'dbo.ReplyDecisions'))
    CREATE NONCLUSTERED INDEX [IX_ReplyDecisions_EmailId] ON dbo.ReplyDecisions ([EmailId] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SenderSuppressions_AddressOrDomain' AND object_id = OBJECT_ID(N'dbo.SenderSuppressions'))
    CREATE UNIQUE NONCLUSTERED INDEX [IX_SenderSuppressions_AddressOrDomain] ON dbo.SenderSuppressions ([AddressOrDomain] ASC);
GO

/* Table documentation (sys.extended_properties) */
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.AiProcessingLogs') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'AI service layer call log: tokens, latency, outcome and estimated cost per operation (design §15.6).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'AiProcessingLogs';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.AnswerTemplates') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Approved message templates (FAQ, acknowledgement, request-more-information) per language (design §7.9, 6.6).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'AnswerTemplates';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.AuditLogs') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Security and administrative events only; lifecycle events live in CaseHistory (design §14.8).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'AuditLogs';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.Categories') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Email categories; ReplyAllAllowed defaults off (design §7.2, 12.2).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'Categories';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.CustomerFeedback') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Was-this-helpful feedback captured against replies (design §5.6).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'CustomerFeedback';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.EscalationRoutingRules') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Ordered team-routing rules; the first match wins and the default team catches the rest (design §5.7).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'EscalationRoutingRules';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.InboxMessages') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Consumer-side dedupe: a queue MessageId is processed once per handler (design §14.4).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'InboxMessages';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.KnowledgeDocuments') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Source policy documents behind FAQ answers (design §11).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'KnowledgeDocuments';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.OutboxMessages') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Transactional outbox; written in the same transaction as the data change (design §11.1, 14.4).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'OutboxMessages';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.OutlookFolders') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Operational folder mapping; folder location never defines processing status (design §5.4).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'OutlookFolders';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.ReferenceCounters') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Atomic per-year counter behind SLK-YYYY-NNNNNN reference numbers (design §6.2).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'ReferenceCounters';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.SenderSuppressions') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Blocked senders and domains managed from the portal (design §5.5).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'SenderSuppressions';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.SystemSettings') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Runtime settings: kill switch, mode, SLA minutes, reply limits, retention, budget caps.', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'SystemSettings';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.WebhookSubscriptions') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Graph subscription lifecycle state; renew before expiry (design §8.7).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'WebhookSubscriptions';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.AutomationRules') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Per category/language automation switch and the two thresholds that must both pass (design §7.14).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'AutomationRules';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.Cases') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'One row per customer issue; ReferenceNo is the only customer-facing identifier (design §6).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'Cases';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.FaqQuestions') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Immutable FAQ versions; approved rows are never edited in place (design §7.14).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'FaqQuestions';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.CaseAssignments') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Assignment rows, never overwritten; one active row per case (filtered unique index, design §5.8).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'CaseAssignments';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.CaseHistory') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Authoritative lifecycle record: status changes, assignments, AI/policy decisions, merge/split, human actions (design §14.8).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'CaseHistory';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.CaseNotes') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Internal (never emailed) and customer-visible case notes (design §5.8).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'CaseNotes';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.CaseParticipants') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Every address linked to a case with role and authorisation status; a reference alone never grants access (design §6.7).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'CaseParticipants';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.Emails') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'One row per message, in and out; unique immutable identifiers prevent duplicate ingestion (design §5.1, 11.2).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'Emails';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.EmailThreads') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Mapping between Outlook conversation IDs and cases (design §6.3).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'EmailThreads';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.HumanEscalations') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Human queue item with priority, reason, SLA due time and breach tracking (design §5.7, 5.8).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'HumanEscalations';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.FaqExamples') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Alternative phrasings used by deterministic FAQ matching (design §7.5).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'FaqExamples';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.Attachments') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Attachment metadata and scan lifecycle; file content lives in object storage (design §13.6).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'Attachments';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.EmailClassifications') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Stage 1 classifier output; one row per email (design §7.3).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'EmailClassifications';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.FaqMatches') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Stage 2 match result with score and margin, stored separately from classification confidence (design §7.14).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'FaqMatches';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.OutgoingReplies') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Reply send intent and outcome; idempotency key prevents double sends (design §8.5).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'OutgoingReplies';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.OutlookSyncActions') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Folder/category/read-state actions with their own retry state (design §14.6).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'OutlookSyncActions';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.ProcessingAttempts') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Per-stage processing attempts for observability and dead-letter triage (design §14.4).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'ProcessingAttempts';
GO
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.ReplyDecisions') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Automatic-send decision record with every check that passed or failed (design §7.15).', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'ReplyDecisions';
GO
