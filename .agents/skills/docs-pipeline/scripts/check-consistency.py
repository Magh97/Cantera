"""Gate 3 of 4 - cross-consistency.

The same fact is declared in several documents. Every declaration is compared
against the set it describes, so a stale sentence is a failure and not a style
issue. Nothing here trusts a number that it did not compute from the sources.

Usage: python check-consistency.py [root]
"""

from __future__ import annotations

import math
import re
import sys
from pathlib import Path

from _common import (
    CREATE_TABLE_RE,
    NFR_RE,
    REQ_RE,
    TASK_RE,
    Report,
    cells,
    numbered_lines,
    openapi_operations,
    read,
)

WORDS = {
    "one": 1, "two": 2, "three": 3, "four": 4, "five": 5, "six": 6,
    "seven": 7, "eight": 8, "nine": 9, "ten": 10, "eleven": 11, "twelve": 12,
}
MODULE_RE = re.compile(r"^## [A-Z]{3}\s+[\-\u2013\u2014]")
NFR_GROUP_RE = re.compile(r"^## NFR-\d")
ADR_FILE_RE = re.compile(r"^\d{4}-.*\.md$")
DELIVERY_RE = re.compile(r"^\|\s*v\d+\.\d+\s*\|\s*\*\*(\d+\.\d+\.\d+)\*\*\s*\|")


def metrics(root: Path) -> dict[str, int]:
    requirements = read(root / "docs" / "REQUIREMENTS.md")
    nfr_text = read(root / "docs" / "NFR.md")
    tasks_text = read(root / "docs" / "TASKS.md")
    roadmap = read(root / "docs" / "ROADMAP.md")
    trace = read(root / "docs" / "TRACEABILITY.md")

    task_rows = [cells(line) for line in tasks_text.splitlines() if TASK_RE.match(line)]
    traced_wave = {req for row in task_rows if len(row) > 3
                   for req in re.findall(r"[A-Z]{3}-\d{2}", row[3])}
    return {
        "requirements": len({m.group(1) for line in requirements.splitlines()
                             if (m := REQ_RE.match(line))}),
        "modules": sum(1 for line in requirements.splitlines() if MODULE_RE.match(line)),
        "nfr_targets": len({m.group(1) for line in nfr_text.splitlines()
                            if (m := NFR_RE.match(line))}),
        "nfr_groups": sum(1 for line in nfr_text.splitlines() if NFR_GROUP_RE.match(line)),
        "tables": len(CREATE_TABLE_RE.findall(read(root / "docs" / "SCHEMA.md"))),
        "operations": len(openapi_operations(read(root / "docs" / "api" / "openapi.yaml"))),
        "adrs": sum(1 for p in (root / "docs" / "adr").iterdir() if ADR_FILE_RE.match(p.name)),
        "tasks": len(task_rows),
        "hours": sum(int(re.search(r"(\d+)", row[5]).group(1)) for row in task_rows if re.search(r"\d", row[5])),
        "points": sum(int(row[6]) for row in task_rows if row[6].isdigit()),
        "slices": sum(1 for line in roadmap.splitlines() if DELIVERY_RE.match(line)),
        "roadmap_hours": roadmap_hours(roadmap),
        "traced": len(traced_wave),
    }


def roadmap_hours(roadmap: str) -> int:
    """Sum the hours column of the release overview table."""
    total = 0
    for line in roadmap.splitlines():
        row = cells(line)
        if len(row) != 6 or not re.fullmatch(r"\*\*v\d+\.\d+\*\*", row[0]):
            continue
        match = re.search(r"(\d+)\s*h", row[4])
        if match:
            total += int(match.group(1))
    return total


CHECKS: list[tuple[str, str, list[tuple[int, str]]]] = [
    ("README.md", r"(\d+) across (\d+) modules", [(1, "requirements"), (2, "modules")]),
    ("README.md", r"(\d+) in (\d+) groups", [(1, "nfr_targets"), (2, "nfr_groups")]),
    ("README.md", r"\| Data model \| (\d+) tables", [(1, "tables")]),
    ("README.md", r"\| API contract \| (\d+) operations", [(1, "operations")]),
    ("README.md", r"\| Decision records \| (\d+)", [(1, "adrs")]),
    ("README.md", r"(\d+) tasks · (\d+) h", [(1, "tasks"), (2, "hours")]),
    ("README.md", r"(\d+) h, about (\d+) with integration", [(1, "roadmap_hours"), (2, "integration")]),
    ("CHANGELOG.md", r"(\d+) functional requirements across (\d+) modules", [(1, "requirements"), (2, "modules")]),
    ("CHANGELOG.md", r"(\d+) non-functional targets", [(1, "nfr_targets")]),
    ("CHANGELOG.md", r"(\d+) tables", [(1, "tables")]),
    ("CHANGELOG.md", r"(\d+) API operations", [(1, "operations")]),
    ("CHANGELOG.md", r"(\w+) architecture decision records", [(1, "adrs")]),
    ("CHANGELOG.md", r"(\d+) atomic tasks", [(1, "tasks")]),
    ("docs/ROADMAP.md", r"(\d+) requirements · (\d+) slices · (\d+) h", [(1, "requirements"), (2, "slices"), (3, "roadmap_hours")]),
    ("docs/TASKS.md", r"(\d+) tareas · (\d+) h · (\d+) puntos", [(1, "tasks"), (2, "hours"), (3, "points")]),
    ("docs/TASKS.md", r"(\d+) IDs de los (\d+)", [(1, "traced"), (2, "requirements")]),
]


def run(root: Path, report: Report | None = None) -> Report:
    report = report or Report("cross-consistency")
    truth = metrics(root)
    truth["integration"] = math.ceil(truth["roadmap_hours"] * 1.18)

    for filename, pattern, groups in CHECKS:
        path = root / filename
        if not path.is_file():
            report.error(filename, 0, "document is missing")
            continue
        compiled = re.compile(pattern)
        found = False
        for number, line in numbered_lines(path):
            for match in compiled.finditer(line):
                found = True
                for index, metric in groups:
                    report.counted()
                    raw = match.group(index)
                    declared = WORDS.get(raw.lower())
                    declared = declared if declared is not None else int(raw)
                    if declared != truth[metric]:
                        report.error(filename, number,
                                     f"declares {declared} for {metric}, the set has {truth[metric]}")
        report.counted()
        if not found:
            report.warn(filename, 0, f"declaration not found: {pattern}")

    return report


if __name__ == "__main__":
    sys.exit(run(Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()).emit())
