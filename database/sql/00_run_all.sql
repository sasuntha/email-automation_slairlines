SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
/* ============================================================================
   SriLankan Airlines — AI Email Automation Platform
   00_run_all.sql — run every script in order.

   Open in SQL Server Management Studio / Azure Data Studio and enable
   SQLCMD mode (Query ▸ SQLCMD Mode) before executing, because the :r
   commands below are SQLCMD directives.
   ============================================================================ */

:r ".\01_tables.sql"
:r ".\02_constraints.sql"
:r ".\03_reference_number.sql"
:r ".\04_programmability.sql"
:r ".\05_seed.sql"
:r ".\06_permissions.sql"
:r ".\07_ef_history.sql"   -- optional: only when EF Core did NOT create the schema
-- :r ".\08_optional.sql"      -- optional hardening; review and uncomment inside the file
:r ".\09_faq_embeddings.sql"  -- embedding FAQ matching; skip if EF Core manages the schema
:r ".\10_mail_safety.sql"
