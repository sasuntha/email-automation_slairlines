/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   03_reference_number.sql — atomic SLK-YYYY-NNNNNN allocation (design §6.2)

   Two workers can never receive the same number: the counter row is locked with
   UPDLOCK/HOLDLOCK inside an explicit transaction, and dbo.Cases.ReferenceNo
   carries an additional unique index as a final guard.
   ============================================================================ */

CREATE OR ALTER PROCEDURE dbo.usp_GenerateReferenceNumber
    @Prefix    nvarchar(10) = N'SLK',
    @Reference nvarchar(20) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Year  int   = DATEPART(year, SYSUTCDATETIME());
    DECLARE @Value bigint;
    DECLARE @Allocated TABLE ([LastValue] bigint);

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.ReferenceCounters WITH (UPDLOCK, HOLDLOCK) WHERE [Year] = @Year)
        INSERT INTO dbo.ReferenceCounters ([Year], [LastValue], [Version]) VALUES (@Year, 0, 0);

    UPDATE dbo.ReferenceCounters
       SET [LastValue] = [LastValue] + 1
     OUTPUT inserted.[LastValue] INTO @Allocated
     WHERE [Year] = @Year;

    SELECT @Value = [LastValue] FROM @Allocated;

    COMMIT TRANSACTION;

    SET @Reference = @Prefix + N'-' + CAST(@Year AS nvarchar(4)) + N'-' + RIGHT(N'000000' + CAST(@Value AS nvarchar(6)), 6);
END
GO

/* Self-test (optional):
DECLARE @ref nvarchar(20);
EXEC dbo.usp_GenerateReferenceNumber @Reference = @ref OUTPUT;
SELECT @ref AS ReferenceNumber;   -- e.g. SLK-2026-000001
*/

/* --------------------------------------------------------------------------- */
/* Alternative required by some DBA standards: a pure SEQUENCE object.
   The application uses the ReferenceCounters table above, so this object is
   provided only for reporting/legacy integrations and is NOT used to allocate
   customer references. Uncomment to enable.

CREATE SEQUENCE dbo.SQ_ReferenceNumber AS bigint START WITH 1 INCREMENT BY 1 NO CYCLE;
-- Usage: SELECT NEXT VALUE FOR dbo.SQ_ReferenceNumber;
*/
