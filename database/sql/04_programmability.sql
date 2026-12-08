/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   04_programmability.sql — reporting views and maintenance procedures.

   All procedures are idempotent operations the application workers also perform;
   they are provided so SQL Server Agent jobs or DBA runbooks can execute the
   same sweeps outside the application (design §14.4, §5.8, §13.5).
   ============================================================================ */

/* ------------------------------------------------------------------ *\
   Views used by the staff portal and reporting
\* ------------------------------------------------------------------ */

CREATE OR ALTER VIEW dbo.vw_HumanQueue
AS
SELECT  he.[Id]                                   AS EscalationId,
        c.[Id]                                    AS CaseId,
        c.[ReferenceNo],
        he.[EmailId],
        he.[Team],
        he.[Priority],
        he.[Status],
        he.[ReasonCode],
        he.[EscalationReason],
        he.[SlaDueAt],
        he.[SlaBreachedAt],
        he.[CreatedAt],
        CASE WHEN he.[SlaDueAt] < SYSUTCDATETIME() THEN 1 ELSE 0 END AS IsOverdue,
        act.[AgentId]                             AS Assignee,
        latest.[Subject]                          AS LastSubject,
        latest.[ReceivedAt]                       AS LastReceivedAt,
        cat.[Name]                                AS Category
FROM dbo.HumanEscalations AS he
JOIN dbo.Cases            AS c     ON c.[Id] = he.[CaseId]
LEFT JOIN dbo.Categories AS cat ON cat.[Id] = c.[CategoryId]
OUTER APPLY (SELECT TOP (1) a.[AgentId] FROM dbo.CaseAssignments AS a
             WHERE a.[CaseId] = c.[Id] AND a.[UnassignedAt] IS NULL) AS act
OUTER APPLY (SELECT TOP (1) e.[Subject], e.[ReceivedAt] FROM dbo.Emails AS e
             WHERE e.[CaseId] = c.[Id] ORDER BY e.[ReceivedAt] DESC) AS latest
WHERE he.[Status] <> 'Resolved';
GO

CREATE OR ALTER VIEW dbo.vw_DeadLetters
AS
SELECT  e.[Id]            AS EmailId,
        e.[CaseId],
        c.[ReferenceNo],
        e.[SenderAddress],
        e.[Subject],
        e.[ProcessingStatus],
        e.[Attempts],
        e.[LastError],
        e.[ReceivedAt],
        e.[CorrelationId]
FROM dbo.Emails AS e
LEFT JOIN dbo.Cases AS c ON c.[Id] = e.[CaseId]
WHERE e.[ProcessingStatus] IN (N'Failed', N'ManuallyHandled');
GO

CREATE OR ALTER VIEW dbo.vw_AiUsageDaily
AS
SELECT  CONVERT(date, [CreatedAt] AT TIME ZONE 'UTC') AS [Day],
        [Operation],
        COUNT(*)                                                    AS Calls,
        SUM(CAST([InputTokens] AS bigint) + CAST([OutputTokens] AS bigint)) AS Tokens,
        SUM([EstimatedCost])                                        AS Cost,
        SUM(CASE WHEN [Outcome] <> 'Success' THEN 1 ELSE 0 END)     AS Errors,
        AVG(CAST([LatencyMs] AS float))                             AS AvgLatencyMs
FROM dbo.AiProcessingLogs
GROUP BY CONVERT(date, [CreatedAt] AT TIME ZONE 'UTC'), [Operation];
GO

CREATE OR ALTER VIEW dbo.vw_VolumeDaily
AS
SELECT  CONVERT(date, [ReceivedAt] AT TIME ZONE 'UTC') AS [Day],
        COUNT(*)                                             AS Inbound,
        SUM(CASE WHEN [ProcessingStatus] = 'AutoReplied' THEN 1 ELSE 0 END) AS AutoReplied,
        SUM(CASE WHEN [ProcessingStatus] = 'PendingHuman' THEN 1 ELSE 0 END) AS PendingHuman,
        SUM(CASE WHEN [ProcessingStatus] = 'Ignored'     THEN 1 ELSE 0 END) AS Ignored,
        SUM(CASE WHEN [ProcessingStatus] = 'Failed'      THEN 1 ELSE 0 END) AS Failed
FROM dbo.Emails
WHERE [Direction] = 'In'
GROUP BY CONVERT(date, [ReceivedAt] AT TIME ZONE 'UTC');
GO

CREATE OR ALTER VIEW dbo.vw_StatusSummary
AS
SELECT  [ProcessingStatus],
        COUNT(*)                                        AS Total,
        MIN([ReceivedAt])                               AS OldestReceivedAt,
        MAX([ReceivedAt])                               AS LatestReceivedAt
FROM dbo.Emails
GROUP BY [ProcessingStatus];
GO

CREATE OR ALTER VIEW dbo.vw_CategorySummary
AS
SELECT  cat.[Name]      AS Category,
        COUNT(*)        AS Classified,
        SUM(CASE WHEN ec.[Urgency] = 'Urgent' THEN 1 ELSE 0 END) AS Urgent,
        AVG(CAST(ec.[ConfidenceScore] AS float))                 AS AvgConfidence
FROM dbo.EmailClassifications AS ec
JOIN dbo.Categories      AS cat ON cat.[Id] = ec.[CategoryId]
GROUP BY cat.[Name];
GO

CREATE OR ALTER VIEW dbo.vw_LanguageSummary
AS
SELECT  [Language],
        COUNT(*) AS Total
FROM dbo.EmailClassifications
GROUP BY [Language];
GO

CREATE OR ALTER VIEW dbo.vw_SlaOverview
AS
SELECT  he.[Id]            AS EscalationId,
        c.[ReferenceNo],
        he.[Team],
        he.[Priority],
        he.[Status],
        he.[SlaDueAt],
        he.[SlaBreachedAt],
        DATEDIFF(minute, SYSUTCDATETIME(), he.[SlaDueAt]) AS MinutesRemaining,
        CASE
            WHEN he.[SlaBreachedAt] IS NOT NULL THEN 'Breached'
            WHEN he.[SlaDueAt] < DATEADD(minute, 30, SYSUTCDATETIME()) THEN 'AtRisk'
            ELSE 'OnTrack'
        END AS SlaState
FROM dbo.HumanEscalations AS he
JOIN dbo.Cases            AS c ON c.[Id] = he.[CaseId]
WHERE he.[Status] <> 'Resolved';
GO

/* ------------------------------------------------------------------ *\
   Maintenance procedures
\* ------------------------------------------------------------------ */

/* Recovery sweep (design §14.4): re-queue emails whose processing lease expired.
   Mirrors the application's RecoverySweepWorker. */
CREATE OR ALTER PROCEDURE dbo.usp_RequeueExpiredLeases
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    UPDATE dbo.Emails WITH (ROWLOCK, UPDLOCK, READPAST)
       SET [ProcessingStatus]         = N'Queued',
           [ProcessingLeaseExpiresAt] = NULL,
           [ProcessingWorkerId]       = NULL
     OUTPUT inserted.[Id], inserted.[Attempts]
     WHERE [ProcessingStatus] = N'Processing'
       AND [ProcessingLeaseExpiresAt] IS NOT NULL
       AND [ProcessingLeaseExpiresAt] < SYSUTCDATETIME();
END
GO

/* SLA sweep (design §5.8): mark breaches, raise priority one level (never above
   Urgent), sync the case and write the case-history rows. */
CREATE OR ALTER PROCEDURE dbo.usp_MarkSlaBreaches
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @now datetime2 = SYSUTCDATETIME();
    DECLARE @breached TABLE ([Id] bigint, [CaseId] bigint, [Priority] nvarchar(40));

    UPDATE he
       SET [SlaBreachedAt] = @now,
           [Priority] = CASE he.[Priority]
                            WHEN 'Low'    THEN 'Normal'
                            WHEN 'Normal' THEN 'High'
                            WHEN 'High'   THEN 'Urgent'
                            ELSE he.[Priority]
                        END
    OUTPUT inserted.[Id], inserted.[CaseId], inserted.[Priority] INTO @breached
    FROM dbo.HumanEscalations AS he
    WHERE he.[Status] <> N'Resolved'
      AND he.[SlaDueAt] < @now
      AND he.[SlaBreachedAt] IS NULL;

    UPDATE c
       SET c.[Priority] = b.[Priority],
           c.[SlaDueAt] = @now
    FROM dbo.Cases AS c
    JOIN @breached AS b ON b.[CaseId] = c.[Id];

    INSERT INTO dbo.CaseHistory
        ([CaseId], [EmailId], [EntityType], [EntityId], [EventType], [PreviousStatus],
         [NewStatus], [ActorType], [Reason], [Timestamp], [Details])
    SELECT b.[CaseId], NULL, N'Escalation', b.[Id], N'SlaBreached', NULL, NULL,
           N'System', N'Service-level target breached', @now, N'Priority raised to ' + b.[Priority]
    FROM @breached AS b;

    SELECT b.[Id] AS EscalationId, b.[CaseId], b.[Priority] FROM @breached AS b;
END
GO

/* Auto-close cases whose reopen window has elapsed (design §6.4, §14.1).
   Skips cases that still have inbound mail queued or processing (§14.8). */
CREATE OR ALTER PROCEDURE dbo.usp_CloseStaleCases
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @days int =
        (SELECT TRY_CAST([Value] AS int) FROM dbo.SystemSettings WHERE [Key] = N'reopen.window.days');
    IF @days IS NULL SET @days = 14;

    DECLARE @now datetime2 = SYSUTCDATETIME();
    DECLARE @closed TABLE ([Id] bigint, [PreviousStatus] nvarchar(40));

    UPDATE c
       SET c.[Status]    = N'Closed',
           c.[ResolvedAt] = COALESCE(c.[ResolvedAt], @now)
    OUTPUT inserted.[Id], deleted.[Status] INTO @closed
    FROM dbo.Cases AS c
    WHERE c.[Status] IN (N'Answered', N'Resolved')
      AND DATEDIFF(day, COALESCE(c.[ResolvedAt], c.[OpenedAt]), @now) >= @days
      AND NOT EXISTS (SELECT 1 FROM dbo.Emails AS e
                      WHERE e.[CaseId] = c.[Id]
                        AND e.[Direction] = N'In'
                        AND e.[ProcessingStatus] IN (N'Queued', N'Processing'));

    INSERT INTO dbo.CaseHistory
        ([CaseId], [EmailId], [EntityType], [EntityId], [EventType], [PreviousStatus],
         [NewStatus], [ActorType], [Reason], [Timestamp], [Details])
    SELECT b.[Id], NULL, N'Case', b.[Id], N'StatusChanged', b.[PreviousStatus], N'Closed',
           N'System', N'Reopen window elapsed; closed automatically', @now, NULL
    FROM @closed AS b;

    SELECT b.[Id] AS CaseId, b.[PreviousStatus] FROM @closed AS b;
END
GO

/* Retention and deletion (design §13.5):
   - honours the legal-hold switch in SystemSettings;
   - redacts email body content past retention (rows stay for case history);
   - deletes expired AI logs and audit records;
   - deletes expired attachment rows and returns their storage references so the
     object-storage deletion job can remove the files;
   - RetentionUntil overrides the SystemSettings day counts when set. */
CREATE OR ALTER PROCEDURE dbo.usp_RetentionCleanup
    @BatchSize int = 1000
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @now datetime2 = SYSUTCDATETIME();

    IF EXISTS (SELECT 1 FROM dbo.SystemSettings WHERE [Key] = N'retention.legal_hold' AND [Value] = N'true')
    BEGIN
        SELECT N'Legal hold active; nothing was deleted.' AS Result;
        RETURN;
    END

    DECLARE @emailDays int = ISNULL((SELECT TRY_CAST([Value] AS int) FROM dbo.SystemSettings WHERE [Key] = N'retention.emails.days'),      730);
    DECLARE @attDays   int = ISNULL((SELECT TRY_CAST([Value] AS int) FROM dbo.SystemSettings WHERE [Key] = N'retention.attachments.days'), 730);
    DECLARE @aiDays    int = ISNULL((SELECT TRY_CAST([Value] AS int) FROM dbo.SystemSettings WHERE [Key] = N'retention.ai_logs.days'),     400);
    DECLARE @auditDays int = ISNULL((SELECT TRY_CAST([Value] AS int) FROM dbo.SystemSettings WHERE [Key] = N'retention.audit.days'),      2555);

    /* 1. Redact email bodies; the case record survives. */
    DECLARE @redacted int;
    BEGIN TRAN;

    UPDATE TOP (@BatchSize) e
       SET e.[BodyText] = NULL, e.[BodyReference] = NULL
    FROM dbo.Emails AS e
    WHERE (e.[BodyText] IS NOT NULL OR e.[BodyReference] IS NOT NULL)
      AND ((e.[RetentionUntil] IS NOT NULL AND e.[RetentionUntil] <= @now)
        OR (e.[RetentionUntil] IS NULL AND e.[ReceivedAt] < DATEADD(day, -@emailDays, @now)));
    SET @redacted = @@ROWCOUNT;

    /* 2. AI inputs/outputs. */
    DECLARE @aiDeleted int;
    DELETE TOP (@BatchSize) l
    FROM dbo.AiProcessingLogs AS l
    WHERE (l.[RetentionUntil] IS NOT NULL AND l.[RetentionUntil] <= @now)
       OR (l.[RetentionUntil] IS NULL AND l.[CreatedAt] < DATEADD(day, -@aiDays, @now));
    SET @aiDeleted = @@ROWCOUNT;

    /* 3. Audit records. */
    DECLARE @auditDeleted int;
    DELETE TOP (@BatchSize) a
    FROM dbo.AuditLogs AS a
    WHERE (a.[RetentionUntil] IS NOT NULL AND a.[RetentionUntil] <= @now)
       OR (a.[RetentionUntil] IS NULL AND a.[Timestamp] < DATEADD(day, -@auditDays, @now));
    SET @auditDeleted = @@ROWCOUNT;

    /* 4. Attachment rows (files are deleted by the storage job). */
    DECLARE @removed TABLE ([StorageReference] nvarchar(500));
    DECLARE @attDeleted int;
    DELETE TOP (@BatchSize) att
    OUTPUT deleted.[StorageReference] INTO @removed
    FROM dbo.Attachments AS att
    WHERE (att.[RetentionUntil] IS NOT NULL AND att.[RetentionUntil] <= @now)
       OR (att.[RetentionUntil] IS NULL AND EXISTS
              (SELECT 1 FROM dbo.Emails AS e
               WHERE e.[Id] = att.[EmailId]
                 AND e.[ReceivedAt] < DATEADD(day, -@attDays, @now)));
    SET @attDeleted = @@ROWCOUNT;

    COMMIT TRAN;

    SELECT @redacted AS EmailsRedacted, @aiDeleted AS AiLogsDeleted,
           @auditDeleted AS AuditLogsDeleted, @attDeleted AS AttachmentsDeleted;

    SELECT [StorageReference] FROM @removed AS RemovedStorageReferences;  -- hand to the object-storage deletion job
END
GO
