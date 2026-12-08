#!/usr/bin/env python3
"""Post-generation sanity checks that the dedicated validator does not cover:
FK creation order inside 01_tables.sql and the UTC default target list in 02."""
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
t01 = (ROOT / "database/sql/01_tables.sql").read_text()
t02 = (ROOT / "database/sql/02_constraints.sql").read_text()

order = [m.group(1) for m in re.finditer(r"CREATE TABLE dbo\.(\w+) \(", t01)]
idx = {t: i for i, t in enumerate(order)}
bad = []
for m in re.finditer(r"CREATE TABLE dbo\.(\w+) \((.*?)\n    \);", t01, re.S):
    table, body = m.groups()
    for fk in re.finditer(r"FOREIGN KEY \(\[\w+\]\) REFERENCES dbo\.(\w+)", body):
        principal = fk.group(1)
        if idx.get(principal, 10**9) > idx[table]:
            bad.append((table, principal))
print("FK creation order:", "OK" if not bad else f"FORWARD REFS {bad}")

cols: dict[str, set[str]] = {}
for m in re.finditer(r"CREATE TABLE dbo\.(\w+) \((.*?)\n    \);", t01, re.S):
    cols[m.group(1)] = set(re.findall(r"\n\s+\[(\w+)\]", m.group(2)))

sec = t02[t02.index("@default_columns TABLE"):t02.index("DECLARE @t sysname")]
missing = []
for m in re.finditer(r"\('(\w+)','(\w+)'\)", sec):
    table, column = m.group(1), m.group(2)
    if column == "NULL":
        continue
    if table not in cols or column not in cols[table]:
        missing.append((table, column))
print("datetime default targets:", "OK" if not missing else f"MISSING {missing}")
