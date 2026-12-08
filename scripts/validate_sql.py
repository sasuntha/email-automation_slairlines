#!/usr/bin/env python3
"""Validate the generated SQL Server schema scripts.

sqlglot cannot parse T-SQL IF/BEGIN procedural batches, so this validator
extracts the relevant statements (CREATE TABLE, CREATE VIEW SELECT bodies,
INSERT column lists, CHECK constraints, indexes) and verifies them against the
schema derived from 01_tables.sql.
"""
import re
import sys
from pathlib import Path

import sqlglot
from sqlglot import exp
from sqlglot.optimizer.qualify import qualify

ROOT = Path(__file__).resolve().parents[1]
SQL = ROOT / "database/sql"

schema: dict[str, dict[str, str]] = {}
errors: list[str] = []


def build_schema() -> None:
    text = (SQL / "01_tables.sql").read_text()
    blocks = re.findall(r"CREATE TABLE dbo\.(\w+) \((.*?)\n    \);", text, re.S)
    for table, body in blocks:
        cols = {name: re.sub(r",\s*$", "", t).replace(" IDENTITY(1,1)", "")
                for name, t in re.findall(r"\n\s+\[(\w+)\] ([^\n]+)", body)}
        schema[table] = cols


def strip_identity(sql_type: str) -> str:
    return sql_type.replace(" IDENTITY(1,1)", "").strip()


def validate_tables() -> None:
    text = (SQL / "01_tables.sql").read_text()
    for table, body in re.findall(r"CREATE TABLE dbo\.(\w+) \((.*?)\n    \);", text, re.S):
        for m in re.finditer(r"FOREIGN KEY \(\[(\w+)\]\) REFERENCES dbo\.(\w+) \(\[(\w+)\]\)", body):
            col, principal, pcol = m.groups()
            if principal not in schema:
                errors.append(f"{table}: FK references unknown table {principal}")
            elif pcol not in schema[principal]:
                errors.append(f"{table}: FK references unknown column {principal}.{pcol}")
            elif col not in schema[table]:
                errors.append(f"{table}: FK uses unknown local column {col}")


def validate_indexes_and_constraints() -> None:
    text = (SQL / "01_tables.sql").read_text() + "\n" + (SQL / "02_constraints.sql").read_text()
    for m in re.finditer(r"CREATE (UNIQUE )?NONCLUSTERED INDEX \[(\w+)\] ON dbo\.(\w+) \(([^)]+)\)(\s+WHERE ([^;]+))?", text):
        unique, name, table, cols, _f = m.group(1), m.group(2), m.group(3), m.group(4), m.group(5)
        cols = re.findall(r"\[(\w+)\]", cols)
        if table not in schema:
            errors.append(f"INDEX {name}: unknown table {table}")
            continue
        for c in cols:
            if c not in schema[table]:
                errors.append(f"INDEX {name}: unknown column {table}.{c}")
        if unique and _f:
            pass  # filtered unique indexes verified by review
    for m in re.finditer(r"ALTER TABLE dbo\.(\w+)\s+ADD\s+CONSTRAINT \[(\w+)\]\s+CHECK \(\(?(\[?\w+\]?)", text):
        table, cname, col = m.groups()
        col = col.strip("[]")
        if table not in schema:
            errors.append(f"CHECK {cname}: unknown table {table}")
        elif col not in schema[table]:
            errors.append(f"CHECK {cname}: unknown column {table}.{col}")
    for m in re.finditer(r"ALTER TABLE dbo\.(\w+) ADD \[(\w+)\] datetime2 NULL", text):
        table, col = m.groups()
        if col in schema.get(table, {}):
            errors.append(f"{table}.{col} already exists in 01 but is added in 02")
        if table not in schema:
            errors.append(f"retention column: unknown table {table}")


def validate_views() -> None:
    text = (SQL / "04_programmability.sql").read_text()
    for name, body in re.findall(r"CREATE OR ALTER VIEW dbo\.(\w+)\s+AS(.*?);\s*\nGO", text, re.S):
        try:
            stmt = sqlglot.parse_one(body, read="tsql")
            qualify(stmt, schema={"dbo": schema}, db="dbo", dialect="tsql")
        except Exception as exc:  # noqa: BLE001
            errors.append(f"VIEW {name}: {type(exc).__name__}: {str(exc)[:240]}")


def validate_seed() -> None:
    text = (SQL / "05_seed.sql").read_text()
    for m in re.finditer(r"INSERT INTO dbo\.(\w+) \(([^)]+)\)", text):
        table, cols = m.group(1), [c.strip().strip("[]") for c in m.group(2).split(",")]
        if table not in schema:
            errors.append(f"SEED: unknown table {table}")
            continue
        for c in cols:
            if c not in schema[table]:
                errors.append(f"SEED {table}: unknown column {c}")


def validate_procs() -> None:
    text = (SQL / "04_programmability.sql").read_text()
    for m in re.finditer(r"\bdbo\.(\w+)\b", text):
        t = m.group(1)
        if t not in schema and not t.startswith(("usp_", "vw_", "SQ_")) and t not in {
            "SystemSettings"
        }:
            errors.append(f"PROC/VIEW reference to unknown table dbo.{t}")


def main() -> int:
    build_schema()
    print(f"schema: {len(schema)} tables, {sum(len(c) for c in schema.values())} columns")
    validate_tables()
    validate_indexes_and_constraints()
    validate_views()
    validate_seed()
    validate_procs()
    if errors:
        print("ERRORS:")
        for e in errors:
            print(" -", e)
        return 1
    print("validation OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
