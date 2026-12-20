/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   02_constraints.sql — domain CHECK constraints, business-rule filtered unique
   indexes, operational indexes, UTC defaults, retention columns, column docs.

   Idempotent: safe to re-run, and safe to run after EF Core created the tables.
   ============================================================================ */

/* ------------------------------------------------------------------ *\
   Domain CHECK constraints (string-stored enums used by EF Core)
\* ------------------------------------------------------------------ */

/* Emails */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Emails_Direction')
    ALTER TABLE dbo.Emails ADD CONSTRAINT [CK_Emails_Direction]
        CHECK ([Direction] IN ('In','Out'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Emails_ProcessingStatus')
    ALTER TABLE dbo.Emails ADD CONSTRAINT [CK_Emails_ProcessingStatus]
        CHECK ([ProcessingStatus] IN ('Received','Queued','Processing','Classified','AutoReplyPending','AutoReplied','PendingHuman','Held','Failed','Ignored','ManuallyHandled'));
GO

/* Cases */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Cases_Status')
    ALTER TABLE dbo.Cases ADD CONSTRAINT [CK_Cases_Status]
        CHECK ([Status] IN ('New','Answered','PendingHuman','InProgress','AwaitingCustomer','Resolved','Closed','Reopened','OnHold'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Cases_Priority')
    ALTER TABLE dbo.Cases ADD CONSTRAINT [CK_Cases_Priority]
        CHECK ([Priority] IN ('Urgent','High','Normal','Low'));
GO

/* CaseParticipants */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_CaseParticipants_Role')
    ALTER TABLE dbo.CaseParticipants ADD CONSTRAINT [CK_CaseParticipants_Role]
        CHECK ([Role] IN ('Sender','Cc','TravelAgent','AuthorisedRepresentative'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_CaseParticipants_AuthorisationStatus')
    ALTER TABLE dbo.CaseParticipants ADD CONSTRAINT [CK_CaseParticipants_AuthorisationStatus]
        CHECK ([AuthorisationStatus] IN ('Authorised','CopiedNotAuthorised','Revoked'));
GO

/* FAQ versioning */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_FaqQuestions_ApprovalStatus')
    ALTER TABLE dbo.FaqQuestions ADD CONSTRAINT [CK_FaqQuestions_ApprovalStatus]
        CHECK ([ApprovalStatus] IN ('Draft','PendingApproval','Approved','Retired','Rejected'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AnswerTemplates_ApprovalStatus')
    ALTER TABLE dbo.AnswerTemplates ADD CONSTRAINT [CK_AnswerTemplates_ApprovalStatus]
        CHECK ([ApprovalStatus] IN ('Draft','PendingApproval','Approved','Retired','Rejected'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_FaqQuestions_Thresholds')
    ALTER TABLE dbo.FaqQuestions ADD CONSTRAINT [CK_FaqQuestions_Thresholds]
        CHECK ([Version] >= 1 AND [FaqId] >= 1);
GO

/* Classifications */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_EmailClassifications_Urgency')
    ALTER TABLE dbo.EmailClassifications ADD CONSTRAINT [CK_EmailClassifications_Urgency]
        CHECK ([Urgency] IN ('Urgent','High','Normal','Low'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_EmailClassifications_Confidence')
    ALTER TABLE dbo.EmailClassifications ADD CONSTRAINT [CK_EmailClassifications_Confidence]
        CHECK ([ConfidenceScore] BETWEEN 0 AND 1 AND [LanguageConfidence] BETWEEN 0 AND 1);
GO

/* AI processing logs */
IF EXISTS (SELECT 1 FROM sys.check_constraints
    WHERE name = N'CK_AiProcessingLogs_Operation' AND definition NOT LIKE N'%Embed%')
    ALTER TABLE dbo.AiProcessingLogs DROP CONSTRAINT [CK_AiProcessingLogs_Operation];
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AiProcessingLogs_Operation')
    ALTER TABLE dbo.AiProcessingLogs ADD CONSTRAINT [CK_AiProcessingLogs_Operation]
        CHECK ([Operation] IN ('Classify','Draft','Embed'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AiProcessingLogs_Outcome')
    ALTER TABLE dbo.AiProcessingLogs ADD CONSTRAINT [CK_AiProcessingLogs_Outcome]
        CHECK ([Outcome] IN ('Success','InvalidOutput','Refused','Throttled','Timeout','ProviderError','CircuitOpen'));
GO

/* Decisions and replies */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ReplyDecisions_Decision')
    ALTER TABLE dbo.ReplyDecisions ADD CONSTRAINT [CK_ReplyDecisions_Decision]
        CHECK ([Decision] IN ('AutoReply','Escalate','Hold','Ignore'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_ReplyType')
    ALTER TABLE dbo.OutgoingReplies ADD CONSTRAINT [CK_OutgoingReplies_ReplyType]
        CHECK ([ReplyType] IN ('Auto','Acknowledgement','Human'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_SendStatus')
    ALTER TABLE dbo.OutgoingReplies ADD CONSTRAINT [CK_OutgoingReplies_SendStatus]
        CHECK ([SendStatus] IN ('Pending','DraftCreated','Sending','Sent','SendUnknown','Failed','Cancelled'));
GO

/* Escalations */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_HumanEscalations_Priority')
    ALTER TABLE dbo.HumanEscalations ADD CONSTRAINT [CK_HumanEscalations_Priority]
        CHECK ([Priority] IN ('Urgent','High','Normal','Low'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_HumanEscalations_Status')
    ALTER TABLE dbo.HumanEscalations ADD CONSTRAINT [CK_HumanEscalations_Status]
        CHECK ([Status] IN ('Open','Assigned','InProgress','Resolved'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_EscalationRoutingRules_Priority')
    ALTER TABLE dbo.EscalationRoutingRules ADD CONSTRAINT [CK_EscalationRoutingRules_Priority]
        CHECK ([Priority] IS NULL OR [Priority] IN ('Urgent','High','Normal','Low'));
GO

/* Outlook synchronisation */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutlookSyncActions_ActionType')
    ALTER TABLE dbo.OutlookSyncActions ADD CONSTRAINT [CK_OutlookSyncActions_ActionType]
        CHECK ([ActionType] IN ('FolderMove','Categorise','MarkRead'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutlookSyncActions_Status')
    ALTER TABLE dbo.OutlookSyncActions ADD CONSTRAINT [CK_OutlookSyncActions_Status]
        CHECK ([Status] IN ('Pending','Done','Retrying','Failed','Skipped'));
GO

/* Attachments */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Attachments_ScanStatus')
    ALTER TABLE dbo.Attachments ADD CONSTRAINT [CK_Attachments_ScanStatus]
        CHECK ([ScanStatus] IN ('Pending','Clean','Quarantined','Unscannable'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Attachments_Size')
    ALTER TABLE dbo.Attachments ADD CONSTRAINT [CK_Attachments_Size]
        CHECK ([Size] >= 0);
GO

/* Automation rules */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AutomationRules_Mode')
    ALTER TABLE dbo.AutomationRules ADD CONSTRAINT [CK_AutomationRules_Mode]
        CHECK ([Mode] IN ('Shadow','HumanApprovedDrafts','Automatic'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AutomationRules_Thresholds')
    ALTER TABLE dbo.AutomationRules ADD CONSTRAINT [CK_AutomationRules_Thresholds]
        CHECK ([MinClassificationConfidence] BETWEEN 0 AND 1 AND [MinMatchScore] BETWEEN 0 AND 1);
GO

/* Reference counters and counters */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ReferenceCounters_LastValue')
    ALTER TABLE dbo.ReferenceCounters ADD CONSTRAINT [CK_ReferenceCounters_LastValue]
        CHECK ([LastValue] >= 0);
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Emails_NonNegative')
    ALTER TABLE dbo.Emails ADD CONSTRAINT [CK_Emails_NonNegative]
        CHECK ([ProcessingFence] >= 0 AND [Attempts] >= 0);
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Cases_ReopenCount')
    ALTER TABLE dbo.Cases ADD CONSTRAINT [CK_Cases_ReopenCount]
        CHECK ([ReopenCount] >= 0);
GO

/* ------------------------------------------------------------------ *\
   Logical relationships formalised for production (not mapped by EF Core;
   the application only writes values that already satisfy them).
\* ------------------------------------------------------------------ */

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Cases_RelatedCases_RelatedCaseId')
    ALTER TABLE dbo.Cases ADD CONSTRAINT [FK_Cases_RelatedCases_RelatedCaseId]
        FOREIGN KEY ([RelatedCaseId]) REFERENCES dbo.Cases ([Id]);
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_FaqQuestions_KnowledgeDocuments_DocumentId')
    ALTER TABLE dbo.FaqQuestions ADD CONSTRAINT [FK_FaqQuestions_KnowledgeDocuments_DocumentId]
        FOREIGN KEY ([DocumentId]) REFERENCES dbo.KnowledgeDocuments ([Id]);
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CustomerFeedback_Cases_CaseId')
    ALTER TABLE dbo.CustomerFeedback ADD CONSTRAINT [FK_CustomerFeedback_Cases_CaseId]
        FOREIGN KEY ([CaseId]) REFERENCES dbo.Cases ([Id]);
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CustomerFeedback_OutgoingReplies_ReplyId')
    ALTER TABLE dbo.CustomerFeedback ADD CONSTRAINT [FK_CustomerFeedback_OutgoingReplies_ReplyId]
        FOREIGN KEY ([ReplyId]) REFERENCES dbo.OutgoingReplies ([Id]);
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CaseHistory_Emails_EmailId')
    ALTER TABLE dbo.CaseHistory ADD CONSTRAINT [FK_CaseHistory_Emails_EmailId]
        FOREIGN KEY ([EmailId]) REFERENCES dbo.Emails ([Id]);
GO

/* ------------------------------------------------------------------ *\
   Business-rule filtered unique indexes (design §11.2)
\* ------------------------------------------------------------------ */

/* At most one automatic reply per inbound email (§7.7 check 9, §11.2). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OutgoingReplies_OneAutoReplyPerEmail')
    CREATE UNIQUE NONCLUSTERED INDEX [UX_OutgoingReplies_OneAutoReplyPerEmail]
        ON dbo.OutgoingReplies ([EmailId])
        WHERE [ReplyType] = 'Auto' AND [EmailId] IS NOT NULL;
GO

/* At most one active approved FAQ version per stable FAQ and language (§7.14). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_FaqQuestions_OneActiveApproved')
    CREATE UNIQUE NONCLUSTERED INDEX [UX_FaqQuestions_OneActiveApproved]
        ON dbo.FaqQuestions ([FaqId], [LanguageCode])
        WHERE [ApprovalStatus] = 'Approved' AND [IsActive] = 1;
GO

/* Exactly one active assignment per case; reassignment closes the row first (§5.8). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_CaseAssignments_OneActivePerCase')
    CREATE UNIQUE NONCLUSTERED INDEX [UX_CaseAssignments_OneActivePerCase]
        ON dbo.CaseAssignments ([CaseId])
        WHERE [UnassignedAt] IS NULL;
GO

/* Unpublished outbox rows are peeked in order by the publisher (§14.4). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OutboxMessages_Unpublished')
    CREATE NONCLUSTERED INDEX [IX_OutboxMessages_Unpublished]
        ON dbo.OutboxMessages ([Id])
        WHERE [PublishedAt] IS NULL;
GO

/* Active assignments by agent (§11.2 queue ordering). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CaseAssignments_ActiveByAgent')
    CREATE NONCLUSTERED INDEX [IX_CaseAssignments_ActiveByAgent]
        ON dbo.CaseAssignments ([AgentId])
        WHERE [UnassignedAt] IS NULL;
GO

/* ------------------------------------------------------------------ *\
   Operational indexes added beyond the EF model
\* ------------------------------------------------------------------ */

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Emails_SenderAddress')
    CREATE NONCLUSTERED INDEX [IX_Emails_SenderAddress] ON dbo.Emails ([SenderAddress] ASC, [ReceivedAt] DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Attachments_EmailId_ScanStatus')
    CREATE NONCLUSTERED INDEX [IX_Attachments_EmailId_ScanStatus] ON dbo.Attachments ([EmailId] ASC, [ScanStatus] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WebhookSubscriptions_ExpiresAt')
    CREATE NONCLUSTERED INDEX [IX_WebhookSubscriptions_ExpiresAt] ON dbo.WebhookSubscriptions ([ExpiresAt] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditLogs_Timestamp')
    CREATE NONCLUSTERED INDEX [IX_AuditLogs_Timestamp] ON dbo.AuditLogs ([Timestamp] ASC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AiProcessingLogs_EmailId')
    CREATE NONCLUSTERED INDEX [IX_AiProcessingLogs_EmailId] ON dbo.AiProcessingLogs ([EmailId] ASC);
GO

/* ------------------------------------------------------------------ *\
   Retention columns (design §13.5) — nullable override deadlines.
   The cleanup procedure falls back to SystemSettings day counts when NULL.
\* ------------------------------------------------------------------ */

IF COL_LENGTH(N'dbo.Emails', N'RetentionUntil') IS NULL
    ALTER TABLE dbo.Emails ADD [RetentionUntil] datetime2 NULL;
GO
IF COL_LENGTH(N'dbo.AiProcessingLogs', N'RetentionUntil') IS NULL
    ALTER TABLE dbo.AiProcessingLogs ADD [RetentionUntil] datetime2 NULL;
GO
IF COL_LENGTH(N'dbo.AuditLogs', N'RetentionUntil') IS NULL
    ALTER TABLE dbo.AuditLogs ADD [RetentionUntil] datetime2 NULL;
GO
IF COL_LENGTH(N'dbo.CaseHistory', N'RetentionUntil') IS NULL
    ALTER TABLE dbo.CaseHistory ADD [RetentionUntil] datetime2 NULL;
GO

/* ------------------------------------------------------------------ *\
   UTC defaults for audit timestamps (application also supplies values).
\* ------------------------------------------------------------------ */

DECLARE @default_columns TABLE ([Table] sysname, [Column] sysname);
INSERT INTO @default_columns ([Table], [Column]) VALUES
    ('AiProcessingLogs','CreatedAt'), ('AuditLogs','Timestamp'),
    ('CaseAssignments','AssignedAt'), ('CaseHistory','Timestamp'), ('CaseNotes','CreatedAt'),
    ('Cases','OpenedAt'), ('Categories','CreatedAt'), ('CustomerFeedback','ReceivedAt'),
    ('EmailClassifications','ClassifiedAt'), ('Emails','ReceivedAt'), ('EmailThreads','FirstSeenAt'),
    ('FaqMatches','MatchedAt'), ('FaqQuestions','CreatedAt'), ('HumanEscalations','CreatedAt'),
    ('OutboxMessages','CreatedAt'), ('OutgoingReplies','CreatedAt'), ('OutlookSyncActions','UpdatedAt'),
    ('ProcessingAttempts','StartedAt'), ('ReplyDecisions','DecidedAt'), ('SenderSuppressions','AddedAt'),
    ('SystemSettings','UpdatedAt'), ('AutomationRules','UpdatedAt'), ('InboxMessages','ProcessedAt');

DECLARE @t sysname, @c sysname, @sql nvarchar(max);
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR SELECT [Table], [Column] FROM @default_columns WHERE [Column] IS NOT NULL;
OPEN cur;
FETCH NEXT FROM cur INTO @t, @c;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID(N'dbo.' + @t, N'U') IS NOT NULL AND COL_LENGTH(N'dbo.' + @t, @c) IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.' + @t)
                       AND parent_column_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.' + @t), @c, 'ColumnId'))
    BEGIN
        SET @sql = N'ALTER TABLE dbo.' + QUOTENAME(@t) + N' ADD CONSTRAINT [DF_' + @t + N'_' + @c
                 + N'] DEFAULT SYSUTCDATETIME() FOR ' + QUOTENAME(@c) + N';';
        EXEC (@sql);
    END
    FETCH NEXT FROM cur INTO @t, @c;
END
CLOSE cur; DEALLOCATE cur;
GO

/* ------------------------------------------------------------------ *\
   Column documentation for load-bearing columns
\* ------------------------------------------------------------------ */

DECLARE @col_docs TABLE ([Table] sysname, [Column] sysname, [Doc] nvarchar(500));
INSERT INTO @col_docs ([Table], [Column], [Doc]) VALUES
 ('Cases','ReferenceNo', N'Customer-facing reference SLK-YYYY-NNNNNN. Possession of the number never authorises access to personal data (design 6.2).'),
 ('Cases','Status', N'Case lifecycle status; separate from the email processing status on Emails (design 14.1).'),
 ('Cases','Version', N'Optimistic concurrency token; the API sends it back as If-Match and receives 412 when stale (design 12.2).'),
 ('Cases','SlaDueAt', N'Response-by time derived from the priority SLA rule; raised by the SLA sweep on breach (design 5.7).'),
 ('Emails','ProcessingStatus', N'Technical pipeline status of one message; terminal states are Ignored, AutoReplied, PendingHuman, Held, ManuallyHandled (design 14.5).'),
 ('Emails','ImmutableId', N'Graph immutable message id, unique per MailboxKey; prevents duplicate ingestion (design 8.7, 11.2).'),
 ('Emails','ProcessingLeaseExpiresAt', N'Processing lease; the recovery sweep re-queues rows whose lease expired (design 14.4).'),
 ('Emails','Version', N'Processing fence target; every worker write must match the fence and worker id (design 14.4).'),
 ('Emails','RetentionUntil', N'Retention deadline override; the cleanup job redacts body content after this date (design 13.5).'),
 ('OutgoingReplies','IdempotencyKey', N'Unique send-intent key; a repeated key returns the original reply and never sends twice (design 8.5).'),
 ('OutgoingReplies','SendStatus', N'Pending, DraftCreated, Sending, Sent, SendUnknown, Failed, Cancelled; SendUnknown is resolved only by reconciliation or Operations (design 8.5).'),
 ('ReplyDecisions','ChecksJson', N'Structured record of every eligibility check behind the decision (design 7.15).'),
 ('FaqQuestions','ApprovedAnswer', N'Exactly the text an automatic reply sends; approved versions are immutable (design 7.8, 7.14).'),
 ('FaqQuestions','RequiredInformation', N'JSON array of facts the answer depends on; non-empty blocks automation (design 7.9).'),
 ('AutomationRules','MinClassificationConfidence', N'Stage 1 threshold. Both this and MinMatchScore must pass; neither compensates for the other (design 7.14).'),
 ('HumanEscalations','SlaDueAt', N'Response-by time from the priority SLA rule; breach raises priority one level (design 5.7, 5.8).'),
 ('ReferenceCounters','LastValue', N'Per-year atomic counter behind SLK-YYYY-NNNNNN; allocate via the API or usp_GenerateReferenceNumber (design 6.2).'),
 ('InboxMessages','MessageId', N'Queue MessageId; unique per Handler so redelivered messages are acknowledged without action (design 14.4).'),
 ('OutboxMessages','Payload', N'JSON job payload; written in the same transaction as the state change (design 11.1, 14.4).'),
 ('AuditLogs','Action', N'Security and administrative event; lifecycle events live in CaseHistory (design 14.8).');

DECLARE @t2 sysname, @c2 sysname, @d2 nvarchar(500);
DECLARE cur2 CURSOR LOCAL FAST_FORWARD FOR SELECT [Table], [Column], [Doc] FROM @col_docs;
OPEN cur2;
FETCH NEXT FROM cur2 INTO @t2, @c2, @d2;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID(N'dbo.' + @t2, N'U') IS NOT NULL AND COL_LENGTH(N'dbo.' + @t2, @c2) IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.extended_properties ep
                       WHERE ep.major_id = OBJECT_ID(N'dbo.' + @t2)
                         AND ep.minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.' + @t2), @c2, 'ColumnId')
                         AND ep.name = N'MS_Description')
    BEGIN
        EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = @d2,
             @level0type = N'SCHEMA', @level0name = N'dbo',
             @level1type = N'TABLE', @level1name = @t2,
             @level2type = N'COLUMN', @level2name = @c2;
    END
    FETCH NEXT FROM cur2 INTO @t2, @c2, @d2;
END
CLOSE cur2; DEALLOCATE cur2;
GO
