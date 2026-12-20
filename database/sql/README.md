# Production database schema — MS SQL Server

Complete, idempotent DDL for the AI Email Automation platform, generated 1:1 from the EF Core model the application runs on, plus the SQL Server–specific production layer the design document (v2.2) requires: business-rule filtered unique indexes, domain CHECK constraints, atomic reference-number allocation, maintenance procedures, reporting views, least-privilege roles and seed data.

## Files (run in order)

| File | Contents |
|---|---|
| `00_run_all.sql` | SQLCMD driver (`:r`) — enable SQLCMD mode, then run |
| `01_tables.sql` | 32 base tables, primary keys, foreign keys, 45 indexes, table documentation. Generated from `src/EmailAutomation.Api/Data/Migrations/20261201142533_InitialCreate.cs` by `scripts/gen_sql_schema.py` |
| `02_constraints.sql` | Enum CHECK constraints, the four business-rule filtered unique indexes, operational indexes, retention columns, UTC defaults, column documentation |
| `03_reference_number.sql` | `usp_GenerateReferenceNumber` — atomic `SLK-YYYY-NNNNNN` allocation (UPDLOCK/HOLDLOCK) |
| `04_programmability.sql` | 8 reporting views + `usp_RequeueExpiredLeases`, `usp_MarkSlaBreaches`, `usp_CloseStaleCases`, `usp_RetentionCleanup` |
| `05_seed.sql` | Categories, Outlook folders, routing rules, system settings, automation rules, sample FAQs |
| `06_permissions.sql` | `EmailAutomationApp` (DML + EXECUTE, DELETE denied on authoritative tables) and `EmailAutomationReadOnly` (views + audit) |
| `07_ef_history.sql` | Optional — marks the EF migration as applied when DBAs deploy this schema instead of EF |
| `08_optional.sql` | Commented optional hardening: RCSI, full-text, temporal tables, TDE, masking |
| `09_faq_embeddings.sql` | Embedding FAQ matching: `FaqEmbeddings`, match-scoring columns and EF migration history; skip when EF Core manages migrations |
| `10_mail_safety.sql` | Mail headers, observation flag, folder checks, FAQ row ID, sending timestamps, calendar year key, Cancelled status and EF migration history |
| `shadow_review.sql` | Optional read-only review query for labelled evaluation |

## Upgrading an existing installation

Stop workers, back up the database and review outstanding replies first. Keep global automation in Shadow during the initial mailbox test. Verify that the deployment account can change tables, constraints and extended properties.

- For EF-managed databases apply `20261220054044_MailSafety` through the normal migration process. If the optional reference procedure is installed, refresh it using `03_reference_number.sql`.
- For DBA-managed databases already through `09`, run `10_mail_safety.sql` and refresh `03_reference_number.sql`. The upgrade preserves per-year counts while replacing an identity year with a calendar year. It updates the existing `SendStatus` description when present. Earlier installations must apply the preceding scripts first.
- Fresh DBA deployments use `00_run_all.sql` in SQLCMD mode from this directory. `01_tables.sql` is the base schema. The generator does not replace the incremental scripts.
- The SQL integration test uses Windows integrated authentication. In PowerShell set `$env:MAIL_TEST_SQL_INSTANCE` to a test instance, then run `dotnet test` from the repository root. The test creates and removes a uniquely named database. With the variable unset, the SQL test is skipped.

## Deployment paths

**Path A — EF Core owns the schema (recommended for the app team).**
Let the API run `Database.MigrateAsync()` on startup, then execute `02`, `03`, `04`, `05`, `06`, `08` on top. Everything is guarded, so it is safe on a database EF already created.

**Path B — DBA owns the schema.**
Run `00_run_all.sql` (all files) as DBA, then run `07_ef_history.sql` so the application skips its own migration. EF continues to use the schema normally; it simply has no pending migrations.

> The application role needs only DML + EXECUTE. EF migrations, when they are ever applied, should be run under a migration-capable account, not the service account.

## What the design document calls it vs. what this schema calls it

| Design §11 table | Schema object |
|---|---|
| IncomingEmails *(replaced in v2.0)* | `dbo.Emails` (one row per message, In and Out) |
| EmailResponses *(replaced in v2.0)* | `dbo.OutgoingReplies` |
| EmailCategories | `dbo.Categories` |
| FAQQuestions / FAQExamples | `dbo.FaqQuestions` / `dbo.FaqExamples` |
| SenderSuppressionList | `dbo.SenderSuppressions` |
| ReferenceSequences (SEQUENCE or Year, LastValue) | `dbo.ReferenceCounters` + `usp_GenerateReferenceNumber` |
| all others | same name |

## Business rules enforced in the database

| Rule (design ref) | Enforcement |
|---|---|
| One email per mailbox + immutable id (§11.2) | `UNIQUE (MailboxKey, ImmutableId)` and `(MailboxKey, GraphMessageId)` |
| Unique customer reference (§6.2) | `UNIQUE (ReferenceNo)` + atomic counter procedure |
| At most one automatic reply per inbound email (§7.7, §11.2) | Filtered unique index on `OutgoingReplies(EmailId) WHERE ReplyType='Auto'` |
| Unique idempotency key (§8.5) | `UNIQUE (IdempotencyKey)` |
| One active assignment per case (§5.8) | Filtered unique index `WHERE UnassignedAt IS NULL` |
| One active approved FAQ version per FAQ + language (§7.14) | Filtered unique index `WHERE ApprovalStatus='Approved' AND IsActive=1` |
| Immutable FAQ versions (§7.14) | App rule; CHECK prevents version 0 and re-approval conflicts surface via the unique index |
| JSON payloads well-formed (§11.2) | `ISJSON` CHECK constraints on `ChecksJson`, `Payload`, FAQ condition columns |
| Valid enum values | CHECK constraints on every status/priority/decision/outcome column |
| Inbox dedupe (§14.4) | Composite PK `(MessageId, Handler)` |
| Queue sweeps (§14.4), SLA breach (§5.8), auto-close (§6.4), retention (§13.5) | `usp_*` procedures — idempotent, safe to schedule via SQL Server Agent in addition to the application workers |
| No cascading deletes from Cases (§11.2) | All Case-rooted FKs are NO ACTION; child detail rows are CASCADE only from their own parents (e.g. classification → email) |
| Legal hold (§13.5) | `usp_RetentionCleanup` no-ops while `SystemSettings['retention.legal_hold']='true'` |

## Retention model

`RetentionUntil` columns on `Emails`, `AiProcessingLogs`, `AuditLogs` and `Attachments` override the default day counts held in `SystemSettings` (`retention.emails.days`, `retention.ai_logs.days`, `retention.audit.days`, `retention.attachments.days`). Expired email **bodies are redacted** (rows survive for case history), AI/audit rows and attachment rows are deleted, and the procedure returns `StorageReference` values so the object-storage job can delete the files. The application never sets `RetentionUntil` yet — the defaults apply until the business agrees values per §20.

## Operations notes

- **Timestamps** are `datetime2`, stored UTC (`SYSUTCDATETIME()` defaults); the portal renders Sri Lanka time.
- **Concurrency**: `Version` columns are the optimistic-concurrency tokens the API uses for `If-Match` (§12.2). Do not modify them manually.
- **Agents/schedules**: the sweeps in `04` are the same operations the application workers run; running both is safe (guarded, idempotent).
- **Least privilege**: service account writes through the app role; direct `DELETE` on `Cases`, `Emails`, `CaseHistory`, `OutgoingReplies`, `AuditLogs` is denied. `usp_RetentionCleanup` still works via ownership chaining.
- **Backups/DR**: enable full + log backups (point-in-time) and geo-replication per §14.7; test restore before go-live.
- **Regenerating `01_tables.sql`**: if the EF model changes, run `python3 scripts/gen_sql_schema.py` and `python3 scripts/validate_sql.py`, then re-review the diff. All scripts pass the validator today for the 32 base tables (311 columns); `09_faq_embeddings.sql` adds the later `FaqEmbeddings` table and FAQ match metadata.

## Verification performed

- Generator cross-checks every FK, index and PK column against the parsed EF migration (fails on any mismatch).
- `scripts/validate_sql.py` re-parses the DDL and verifies: all CHECK constraints, filtered/operational indexes and seed inserts reference existing tables/columns; every reporting view qualifies against the schema; retention columns do not collide with the EF model.
- End-to-end behaviour of the reference counter, case/FAQ flows and the sweeps was exercised against the running API (SQLite provider shares the same model; SQL Server DDL is generated from that model's migration).
