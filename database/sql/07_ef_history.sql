/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   07_ef_history.sql — OPTIONAL.

   Run this only if you created the schema with 01–02 and want the application
   to skip its own migration (Program.cs calls Database.MigrateAsync on start).
   If you let EF Core create the schema instead, do NOT run this file.
   ============================================================================ */

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.__EFMigrationsHistory (
        [MigrationId]    nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32)  NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE [MigrationId] = N'20261201142533_InitialCreate')
    INSERT INTO dbo.__EFMigrationsHistory ([MigrationId], [ProductVersion])
    VALUES (N'20261201142533_InitialCreate', N'8.0.11');
GO
