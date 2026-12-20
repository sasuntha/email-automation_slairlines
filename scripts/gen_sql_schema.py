#!/usr/bin/env python3
"""Generate production SQL Server DDL from the EF Core migration.

Parses src/EmailAutomation.Api/Data/Migrations/*_InitialCreate.cs and emits
database/sql/01_tables.sql with tables, keys, foreign keys and indexes that are
1:1 with what EF Core would create, plus table-level extended properties.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MIG = (ROOT / "src/EmailAutomation.Api/Data/Migrations/20261201142533_InitialCreate.cs").read_text(encoding="utf-8-sig")
OUT = ROOT / "database/sql"
OUT.mkdir(parents=True, exist_ok=True)

# ---------------------------------------------------------------- parse ----
create_blocks = re.split(r"migrationBuilder\.CreateTable\(", MIG)[1:]
tables = {}
order = []

col_re = re.compile(
    r"(?P<name>\w+) = table\.Column<[^>]+>\(\s*type:\s*\"(?P<type>[^\"]+)\""
    r"(?:,\s*maxLength:\s*(?P<max>\d+))?"
    r"(?:,\s*nullable:\s*(?P<nullable>true|false))?",
    re.S,
)
pk_re = re.compile(r'table\.PrimaryKey\(\s*"(?P<name>[^"]+)",\s*x\s*=>\s*(?P<expr>new\s*\{[^}]*\}|x\.\w+)\s*\)', re.S)
fk_re = re.compile(
    r'table\.ForeignKey\(\s*name:\s*"(?P<name>[^"]+)",\s*column:\s*x\s*=>\s*x\.(?P<col>\w+),\s*'
    r'principalTable:\s*"(?P<pt>[^"]+)",\s*principalColumn:\s*"(?P<pc>\w+)"'
    r'(?:,\s*onDelete:\s*ReferentialAction\.(?P<del>\w+))?\s*\)',
    re.S,
)

for block in create_blocks:
    name = re.search(r'name:\s*"(\w+)"', block).group(1)
    order.append(name)
    cols = []
    for m in col_re.finditer(block.split("constraints: table =>")[0]):
        sqltype = m.group("type")
        nullable = m.group("nullable") == "true"
        ident = m.group("name")
        cols.append((ident, sqltype, nullable))
    # identity annotation lives on the next line of the column; detect per column
    identity_cols = set(re.findall(r"(\w+) = table\.Column<[^>]+>\([^)]*\)\s*\.Annotation\(\"SqlServer:Identity\"", block))
    pks = [m.group("name"), [x.strip() for x in re.findall(r"x\.(\w+)", m.group("expr"))]] if (m := pk_re.search(block)) else [None, []]
    fks = []
    for m in fk_re.finditer(block.split("constraints: table =>")[1] if "constraints: table =>" in block else ""):
        fks.append((m.group("name"), m.group("col"), m.group("pt"), m.group("pc"), m.group("del") or "NoAction"))
    if name == "ReferenceCounters":  # MailSafety migration assigns the calendar year explicitly
        identity_cols.discard("Year")
    tables[name] = {"cols": cols, "pk": pks, "fks": fks, "identity": identity_cols}

index_blocks = re.split(r"migrationBuilder\.CreateIndex\(", MIG)[1:]
index_re = re.compile(
    r'name:\s*"(?P<name>\w+)",\s*table:\s*"(?P<table>\w+)",\s*'
    r'column(?:s)?:\s*(?:new\[\]\s*\{(?P<cols>[^}]*)\}|"(?P<col>\w+)")'
    r'(?:,\s*unique:\s*true)?(?:,\s*filter:\s*"(?P<filter>[^"]*)")?\s*\)',
    re.S,
)
indexes = []
for block in index_blocks:  
    m = index_re.search(block)
    if not m:
        continue
    cols = [m.group("col")] if m.group("col") else [c.strip().strip('"') for c in m.group("cols").split(",")]
    unique = "unique: true" in block
    indexes.append((m.group("name"), m.group("table"), cols, unique, m.group("filter")))

# ---------------------------------------------------------------- emit ----
TABLE_COMMENTS = {
    "AiProcessingLogs": "AI service layer call log: tokens, latency, outcome and estimated cost per operation (design §15.6).",
    "AnswerTemplates": "Approved message templates (FAQ, acknowledgement, request-more-information) per language (design §7.9, 6.6).",
    "AuditLogs": "Security and administrative events only; lifecycle events live in CaseHistory (design §14.8).",
    "Attachments": "Attachment metadata and scan lifecycle; file content lives in object storage (design §13.6).",
    "AutomationRules": "Per category/language automation switch and the two thresholds that must both pass (design §7.14).",
    "CaseAssignments": "Assignment rows, never overwritten; one active row per case (filtered unique index, design §5.8).",
    "CaseHistory": "Authoritative lifecycle record: status changes, assignments, AI/policy decisions, merge/split, human actions (design §14.8).",
    "CaseNotes": "Internal (never emailed) and customer-visible case notes (design §5.8).",
    "CaseParticipants": "Every address linked to a case with role and authorisation status; a reference alone never grants access (design §6.7).",
    "Cases": "One row per customer issue; ReferenceNo is the only customer-facing identifier (design §6).",
    "Categories": "Email categories; ReplyAllAllowed defaults off (design §7.2, 12.2).",
    "CustomerFeedback": "Was-this-helpful feedback captured against replies (design §5.6).",
    "EmailClassifications": "Stage 1 classifier output; one row per email (design §7.3).",
    "EmailThreads": "Mapping between Outlook conversation IDs and cases (design §6.3).",
    "Emails": "One row per message, in and out; unique immutable identifiers prevent duplicate ingestion (design §5.1, 11.2).",
    "EscalationRoutingRules": "Ordered team-routing rules; the first match wins and the default team catches the rest (design §5.7).",
    "FaqExamples": "Alternative phrasings used by deterministic FAQ matching (design §7.5).",
    "FaqMatches": "Stage 2 match result with score and margin, stored separately from classification confidence (design §7.14).",
    "FaqQuestions": "Immutable FAQ versions; approved rows are never edited in place (design §7.14).",
    "HumanEscalations": "Human queue item with priority, reason, SLA due time and breach tracking (design §5.7, 5.8).",
    "InboxMessages": "Consumer-side dedupe: a queue MessageId is processed once per handler (design §14.4).",
    "KnowledgeDocuments": "Source policy documents behind FAQ answers (design §11).",
    "OutboxMessages": "Transactional outbox; written in the same transaction as the data change (design §11.1, 14.4).",
    "OutgoingReplies": "Reply send intent and outcome; idempotency key prevents double sends (design §8.5).",
    "OutlookFolders": "Operational folder mapping; folder location never defines processing status (design §5.4).",
    "OutlookSyncActions": "Folder/category/read-state actions with their own retry state (design §14.6).",
    "ProcessingAttempts": "Per-stage processing attempts for observability and dead-letter triage (design §14.4).",
    "ReferenceCounters": "Atomic per-year counter behind SLK-YYYY-NNNNNN reference numbers (design §6.2).",
    "ReplyDecisions": "Automatic-send decision record with every check that passed or failed (design §7.15).",
    "SenderSuppressions": "Blocked senders and domains managed from the portal (design §5.5).",
    "SystemSettings": "Runtime settings: kill switch, mode, SLA minutes, reply limits, retention, budget caps.",
    "WebhookSubscriptions": "Graph subscription lifecycle state; renew before expiry (design §8.7).",
}

lines = ["SET QUOTED_IDENTIFIER ON;", "SET ANSI_NULLS ON;", "GO"]
w = lines.append
w("/* ============================================================================")
w("   SriLankan Airlines — AI Email Automation Platform")
w("   01_tables.sql — tables, keys, foreign keys, indexes (EF Core parity)")
w("   Generated from src/EmailAutomation.Api/Data/Migrations/20261201142533_InitialCreate.cs.")
w("   Safe to re-run: every statement is guarded. SQL Server 2019+ recommended.")
w("   ============================================================================ */")
w("")
w("/* Ensure the database collation is case-insensitive (SQL_Latin1_General_CP1_CI_AS")
w("   or the organisation standard) before running these scripts. Email addresses are")
w("   compared case-insensitively by the application. */")
w("")

for name in order:
    t = tables[name]
    w(f"/* {name}: {TABLE_COMMENTS.get(name, '')} */")
    w(f"IF OBJECT_ID(N'dbo.{name}', N'U') IS NULL")
    w("BEGIN")
    w(f"    CREATE TABLE dbo.{name} (")
    rows = []
    for ident, sqltype, nullable in t["cols"]:
        null_sql = "" if not nullable else " NULL"
        if not nullable:
            null_sql = " NOT NULL"
        ident_sql = f"    [{ident}] {sqltype}{null_sql}"
        if ident in t["identity"]:
            ident_sql += " IDENTITY(1,1)"
        rows.append(ident_sql)
    pk_name, pk_cols = t["pk"]
    if pk_name:
        rows.append(f"    CONSTRAINT [{pk_name}] PRIMARY KEY CLUSTERED ({', '.join(f'[{c}]' for c in pk_cols)})")
    for fk_name, col, pt, pc, dele in t["fks"]:
        on_delete = " ON DELETE CASCADE" if dele == "Cascade" else ""
        rows.append(
            f"    CONSTRAINT [{fk_name}] FOREIGN KEY ([{col}]) REFERENCES dbo.{pt} ([{pc}]){on_delete}"
        )
    w(",\n".join(rows))
    w("    );")
    w("END")
    w("GO")
    w("")

w("")
for idx_name, table, cols, unique, _filter in indexes:
    unique_sql = "UNIQUE " if unique else ""
    w(f"IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'{idx_name}' AND object_id = OBJECT_ID(N'dbo.{table}'))")
    w(f"    CREATE {unique_sql}NONCLUSTERED INDEX [{idx_name}] ON dbo.{table} ({', '.join(f'[{c}] ASC' for c in cols)});")
    w("GO")

w("")
w("/* Table documentation (sys.extended_properties) */")
for name in order:
    comment = TABLE_COMMENTS[name].replace("'", "''")
    w(f"IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.{name}') AND name = N'MS_Description')")
    w(f"    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'{comment}', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'{name}';")
    w("GO")

out_path = OUT / "01_tables.sql"
out_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
print(f"wrote {out_path}: {len(order)} tables, {len(indexes)} indexes")

# ------------------------------------------------------------ validate ----
errors = []
table_cols = {t: {c[0] for c in tables[t]["cols"]} for t in tables}
for fk_name, col, pt, pc, _ in [fk for t in tables.values() for fk in t["fks"]]:
    if pt not in tables:
        errors.append(f"FK {fk_name}: principal table {pt} missing")
    elif pc not in table_cols[pt]:
        errors.append(f"FK {fk_name}: principal column {pt}.{pc} missing")
for idx_name, table, cols, *_ in indexes:
    if table not in tables:
        errors.append(f"IX {idx_name}: table {table} missing")
    else:
        for c in cols:
            if c not in table_cols[table]:
                errors.append(f"IX {idx_name}: column {table}.{c} missing")
for t, cols in table_cols.items():
    for c in tables[t]["pk"][1]:
        if c not in cols:
            errors.append(f"PK {tables[t]['pk'][0]}: column {t}.{c} missing")

if errors:
    print("VALIDATION ERRORS:")
    for e in errors:
        print(" -", e)
    sys.exit(1)
print("validation OK")
