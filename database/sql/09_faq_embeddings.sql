/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   09_faq_embeddings.sql — embedding-based FAQ matching.

   Idempotent. Mirrors EF migration 20261208090000_AddFaqEmbeddings.
   Run after 01–08 on a DBA-managed database. If EF Core creates/updates the
   schema (Program.cs calls Database.MigrateAsync), do NOT run this file.
   ============================================================================ */

/* FaqMatches: record which scoring method produced the score and the threshold the decision engine must apply. */
IF COL_LENGTH(N'dbo.FaqMatches', N'ScoringMethod') IS NULL
    ALTER TABLE dbo.FaqMatches ADD [ScoringMethod] nvarchar(120) NOT NULL
        CONSTRAINT [DF_FaqMatches_ScoringMethod] DEFAULT (N'Lexical');
GO
IF COL_LENGTH(N'dbo.FaqMatches', N'LexicalScore') IS NULL
    ALTER TABLE dbo.FaqMatches ADD [LexicalScore] decimal(18,4) NULL;
GO
IF COL_LENGTH(N'dbo.FaqMatches', N'ThresholdApplied') IS NULL
    ALTER TABLE dbo.FaqMatches ADD [ThresholdApplied] decimal(18,4) NULL;
GO

/* FaqEmbeddings: one row per canonical question / example of an approved FAQ version. Vector = little-endian float32. */
IF OBJECT_ID(N'dbo.FaqEmbeddings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FaqEmbeddings (
    [Id] bigint NOT NULL IDENTITY(1,1),
    [QuestionId] bigint NOT NULL,
    [SourceText] nvarchar(1000) NOT NULL,
    [Model] nvarchar(100) NOT NULL,
    [Dimensions] int NOT NULL,
    [Vector] varbinary(max) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_FaqEmbeddings] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [FK_FaqEmbeddings_FaqQuestions_QuestionId] FOREIGN KEY ([QuestionId]) REFERENCES dbo.FaqQuestions ([Id]) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FaqEmbeddings_QuestionId_Model' AND object_id = OBJECT_ID(N'dbo.FaqEmbeddings'))
    CREATE NONCLUSTERED INDEX [IX_FaqEmbeddings_QuestionId_Model] ON dbo.FaqEmbeddings ([QuestionId] ASC, [Model] ASC);
GO

/* Keep EF's history in step when the schema is DBA-managed but the app still runs MigrateAsync. */
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE [MigrationId] = N'20261208090000_AddFaqEmbeddings')
    INSERT INTO dbo.__EFMigrationsHistory ([MigrationId], [ProductVersion])
    VALUES (N'20261208090000_AddFaqEmbeddings', N'8.0.11');
GO
