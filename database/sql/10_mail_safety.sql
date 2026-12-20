SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COLUMNPROPERTY(OBJECT_ID(N'dbo.ReferenceCounters'), 'Year', 'IsIdentity') = 1
BEGIN
    ALTER TABLE dbo.ReferenceCounters ADD CalendarYear int NULL;
    EXEC(N'UPDATE dbo.ReferenceCounters SET CalendarYear = [Year]');
    EXEC(N'ALTER TABLE dbo.ReferenceCounters ALTER COLUMN CalendarYear int NOT NULL');
    ALTER TABLE dbo.ReferenceCounters DROP CONSTRAINT PK_ReferenceCounters;
    ALTER TABLE dbo.ReferenceCounters DROP COLUMN [Year];
    EXEC sys.sp_rename N'dbo.ReferenceCounters.CalendarYear', N'Year', N'COLUMN';
    EXEC(N'ALTER TABLE dbo.ReferenceCounters ADD CONSTRAINT PK_ReferenceCounters PRIMARY KEY ([Year])');
END
IF COL_LENGTH('dbo.Emails', 'AutoSubmitted') IS NULL
    ALTER TABLE dbo.Emails ADD [AutoSubmitted] nvarchar(max) NULL;
IF COL_LENGTH('dbo.Emails', 'Precedence') IS NULL
    ALTER TABLE dbo.Emails ADD [Precedence] nvarchar(max) NULL;
IF COL_LENGTH('dbo.Emails', 'ListId') IS NULL
    ALTER TABLE dbo.Emails ADD [ListId] nvarchar(max) NULL;
IF COL_LENGTH('dbo.Emails', 'AutoResponseSuppress') IS NULL
    ALTER TABLE dbo.Emails ADD [AutoResponseSuppress] nvarchar(max) NULL;
IF COL_LENGTH('dbo.Emails', 'UniqueText') IS NULL
    ALTER TABLE dbo.Emails ADD [UniqueText] nvarchar(max) NULL;
IF COL_LENGTH('dbo.Emails', 'ObservationOnly') IS NULL
    ALTER TABLE dbo.Emails ADD [ObservationOnly] bit NOT NULL DEFAULT 0;
IF COL_LENGTH('dbo.Emails', 'FolderCheckedAt') IS NULL
    ALTER TABLE dbo.Emails ADD [FolderCheckedAt] datetime2 NULL;
IF COL_LENGTH('dbo.OutgoingReplies', 'FaqQuestionId') IS NULL
    ALTER TABLE dbo.OutgoingReplies ADD [FaqQuestionId] bigint NULL;
IF COL_LENGTH('dbo.OutgoingReplies', 'SendStartedAt') IS NULL
    ALTER TABLE dbo.OutgoingReplies ADD [SendStartedAt] datetime2 NULL;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_OutgoingReplies_SendStatus' AND parent_object_id = OBJECT_ID(N'dbo.OutgoingReplies'))
    ALTER TABLE dbo.OutgoingReplies DROP CONSTRAINT CK_OutgoingReplies_SendStatus;
IF EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.OutgoingReplies')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.OutgoingReplies'), 'SendStatus', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_updateextendedproperty @name=N'MS_Description',
        @value=N'Pending, DraftCreated, Sending, Sent, SendUnknown, Failed, Cancelled. Verify uncertain sends before retrying.',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'OutgoingReplies',
        @level2type=N'COLUMN', @level2name=N'SendStatus';
ALTER TABLE dbo.OutgoingReplies WITH CHECK ADD CONSTRAINT CK_OutgoingReplies_SendStatus
    CHECK ([SendStatus] IN ('Pending','DraftCreated','Sending','Sent','SendUnknown','Failed','Cancelled'));
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
    AND NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261220054044_MailSafety')
    INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (N'20261220054044_MailSafety', N'8.0.11');
COMMIT;
GO
