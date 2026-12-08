/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   06_permissions.sql — least-privilege database roles (design §13.7)

   Application role  : read/write on dbo, execute on procedures. Direct DELETE on
   the authoritative tables is denied — deletion happens only through the
   retention procedure (ownership chaining keeps it working).

   Read-only role    : SELECT on reporting views and AuditLogs only.

   The example below uses a contained user so no server login is required;
   replace with a LOGIN-based user or managed-identity user per IT standard.
   ============================================================================ */

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'EmailAutomationApp' AND [type] = 'R')
    CREATE ROLE [EmailAutomationApp];
GO
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'EmailAutomationReadOnly' AND [type] = 'R')
    CREATE ROLE [EmailAutomationReadOnly];
GO

/* ---- map members ----------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'EmailAutomationSvc')
    CREATE USER [EmailAutomationSvc] FOR LOGIN [EmailAutomationSvc];
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'EmailAutomationAuditor')
    CREATE USER [EmailAutomationAuditor] FOR LOGIN [EmailAutomationAuditor];
EXEC sys.sp_addrolemember N'EmailAutomationApp',      N'EmailAutomationSvc';
EXEC sys.sp_addrolemember N'EmailAutomationReadOnly', N'EmailAutomationAuditor';
---------------------------------------------------------------------------- */

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO [EmailAutomationApp];
GRANT EXECUTE ON SCHEMA::dbo TO [EmailAutomationApp];
GRANT VIEW DEFINITION ON SCHEMA::dbo TO [EmailAutomationApp];
GO

/* Deletion of authoritative records is never an application operation.
   The retention procedure still works through ownership chaining. */
DENY DELETE ON OBJECT::dbo.Cases           TO [EmailAutomationApp];
DENY DELETE ON OBJECT::dbo.Emails          TO [EmailAutomationApp];
DENY DELETE ON OBJECT::dbo.CaseHistory     TO [EmailAutomationApp];
DENY DELETE ON OBJECT::dbo.OutgoingReplies TO [EmailAutomationApp];
DENY DELETE ON OBJECT::dbo.AuditLogs       TO [EmailAutomationApp];
GO

/* Auditor: reporting views and the audit trail only. */
GRANT SELECT ON OBJECT::dbo.vw_HumanQueue      TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.vw_DeadLetters     TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.vw_AiUsageDaily    TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.vw_VolumeDaily     TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.vw_StatusSummary   TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.vw_CategorySummary TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.vw_LanguageSummary TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.vw_SlaOverview     TO [EmailAutomationReadOnly];
GRANT SELECT ON OBJECT::dbo.AuditLogs          TO [EmailAutomationReadOnly];
GO
