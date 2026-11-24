"""Gate 2 of 4 - traceability.

Requirement to endpoint, endpoint to requirement, requirement to table.
A requirement with no row here is undesigned. An endpoint with no requirement
is scope creep. An endpoint that is not in the contract is not implementable.

Usage: python check-traceability.py [root]
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

from _common import (
    CREATE_TABLE_RE,
    REQ_RE,
    TASK_RE,
    Report,
    cells,
    numbered_lines,
    openapi_operations,
    operations_in,
    read,
)

PARAM_RE = re.compile(r"\{[^}]+\}")
NON_TABLE_CELL = ("every tenant", "internal", "none", "n/a", "\u2014", "-")


def normalise(operation: tuple[str, str]) -> tuple[str, str]:
    method, path = operation
    path = path.split("?", 1)[0]
    return method, PARAM_RE.sub("{}", path)


def requirement_ids(root: Path) -> set[str]:
    text = read(root / "docs" / "REQUIREMENTS.md")
    return {m.group(1) for m in (REQ_RE.match(line) for line in text.splitlines()) if m}


def schema_tables(root: Path) -> set[str]:
    text = read(root / "docs" / "SCHEMA.md")
    return {m.group(1).lower() for m in CREATE_TABLE_RE.finditer(text)}


def run(root: Path, report: Report | None = None) -> Report:
    report = report or Report("traceability")
    defined = requirement_ids(root)
    tables = schema_tables(root)
    contract = {normalise(op) for op in openapi_operations(read(root / "docs" / "api" / "openapi.yaml"))}
    api_md_ops = {normalise(op) for op in operations_in(read(root / "docs" / "API.md"))}

    trace_path = root / "docs" / "TRACEABILITY.md"
    traced: set[str] = set()
    referenced: set[tuple[str, str]] = set()

    for number, line in numbered_lines(trace_path):
        match = REQ_RE.match(line)
        if not match:
            continue
        req = match.group(1)
        traced.add(req)
        report.counted()
        if req not in defined:
            report.error("docs/TRACEABILITY.md", number, f"{req} is traced but not defined in REQUIREMENTS.md")

        row = cells(line)
        if len(row) != 4:
            continue
        endpoints = row[1]
        table_cell = row[2]
        if not row[3].strip():
            report.error("docs/TRACEABILITY.md", number, f"{req} declares no test")

        for operation in operations_in(endpoints):
            key = normalise(operation)
            referenced.add(key)
            report.counted()
            if key not in contract:
                report.error("docs/TRACEABILITY.md", number,
                             f"{key[0]} {key[1]} is not in docs/api/openapi.yaml")

        lowered = table_cell.lower()
        if any(marker in lowered for marker in NON_TABLE_CELL):
            continue
        for token in re.findall(r"[a-z_][a-z0-9_]*", lowered):
            if len(token) < 3 or token in {"and", "the", "row", "level", "security"}:
                continue
            report.counted()
            if token not in tables:
                report.error("docs/TRACEABILITY.md", number,
                             f"table `{token}` is not defined in docs/SCHEMA.md")

    for req in sorted(defined - traced):
        report.counted()
        report.error("docs/TRACEABILITY.md", 0, f"{req} is defined in REQUIREMENTS.md and never traced")

    tasks_path = root / "docs" / "TASKS.md"
    for number, line in numbered_lines(tasks_path):
        match = TASK_RE.match(line)
        if not match:
            continue
        row = cells(line)
        traza = row[3] if len(row) > 3 else ""
        for req in re.findall(r"[A-Z]{3}-\d{2}", traza):
            report.counted()
            if req not in defined:
                report.error("docs/TASKS.md", number, f"{match.group(1)} traces to {req}, which is undefined")

    for operation in sorted(contract - referenced):
        report.counted()
        if operation in api_md_ops:
            report.warn("docs/api/openapi.yaml", 0,
                        f"{operation[0]} {operation[1]} is in the contract and traced by no requirement")
        else:
            report.error("docs/api/openapi.yaml", 0,
                         f"{operation[0]} {operation[1]} is in neither TRACEABILITY.md nor API.md")

    for operation in sorted(api_md_ops - contract):
        report.counted()
        report.error("docs/API.md", 0, f"{operation[0]} {operation[1]} is documented and absent from the contract")

    return report


if __name__ == "__main__":
    sys.exit(run(Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()).emit())
