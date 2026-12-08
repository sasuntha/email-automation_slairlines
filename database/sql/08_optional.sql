/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   08_optional.sql — OPTIONAL hardening. Everything here is commented out;
   enable only the features the airline's DBA standard requires.
   ============================================================================ */

/* ---------------------------------------------------------------------------
   1. Read-committed snapshot for the database.
   Improves reporting concurrency on the portal (readers no longer block
   writers). Requires an exclusive database connection moment.
   ---------------------------------------------------------------------------

ALTER DATABASE [EmailAutomation] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
*/

/* ---------------------------------------------------------------------------
   2. Full-text search over email bodies (design §9.2 "SQL full-text search").
   Only worth adding if keyword FAQ matching needs body search at scale.
   ---------------------------------------------------------------------------

IF NOT EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = N'FT_EmailAutomation')
    CREATE FULLTEXT CATALOG [FT_EmailAutomation] WITH ACCENT_SENSITIVITY = OFF;

CREATE FULLTEXT INDEX ON dbo.Emails ([BodyText] LANGUAGE 1033)
    KEY INDEX [PK_Emails] ON [FT_EmailAutomation]
    WITH CHANGE_TRACKING = AUTO, STOPLIST = SYSTEM;
*/

/* ---------------------------------------------------------------------------
   3. System-versioned temporal table for Cases (point-in-time history beyond
   CaseHistory). Optional; CaseHistory is the authoritative lifecycle record.
   ---------------------------------------------------------------------------

ALTER TABLE dbo.Cases ADD [SysStartTime] datetime2(2) GENERATED ALWAYS AS ROW START NOT NULL DEFAULT SYSUTCDATETIME(),
                            [SysEndTime]   datetime2(2) GENERATED ALWAYS AS ROW END   NOT NULL DEFAULT '9999-12-31 23:59:59.9999999',
                            PERIOD FOR SYSTEM_TIME ([SysStartTime], [SysEndTime]);
ALTER TABLE dbo.Cases SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = dbo.CasesHistory));
*/

/* ---------------------------------------------------------------------------
   4. Transparent Data Encryption is configured on the SERVER (master db):
   create a certificate, enable encryption on the database. Example:

   -- USE master;
   -- CREATE CERTIFICATE EmailAutomation_TDE WITH SUBJECT = 'Email Automation TDE';
   -- USE [EmailAutomation];
   -- CREATE DATABASE ENCRYPTION KEY WITH ALGORITHM = AES_256 ENCRYPTION BY SERVER CERTIFICATE EmailAutomation_TDE;
   -- ALTER DATABASE [EmailAutomation] SET ENCRYPTION ON;
   --------------------------------------------------------------------------- */

/* ---------------------------------------------------------------------------
   5. Column-level protection for sensitive text (optional). The application
   redacts card numbers before storage, so this is defence in depth only.
   ---------------------------------------------------------------------------

-- Encrypt dbo.Emails.[BodyText] with Always Encrypted (deterministic for equality)
-- or mask it for non-privileged roles:
IF COL_LENGTH(N'dbo.Emails', N'BodyText') IS NOT NULL
    EXEC sys.sp_addextendedproperty @name = N'MS_Description',
         @value = N'Contains customer content; treat as sensitive data (design §13.1).',
         @level0type = N'SCHEMA', @level0name = N'dbo',
         @level1type = N'TABLE', @level1name = N'Emails',
         @level2type = N'COLUMN', @level2name = N'BodyText';
*/
