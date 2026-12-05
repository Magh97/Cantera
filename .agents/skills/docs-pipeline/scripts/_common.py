"""Shared helpers for the documentation gates.

Stdlib only, no third-party dependency. Every gate returns an exit code:
0 when no ERROR finding exists, 1 otherwise. WARN findings never fail a gate.
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path

ERROR = "ERROR"
WARN = "WARN"

REQ_RE = re.compile(r"^\|\s*([A-Z]{3}-\d{2})\s*\|")
TASK_RE = re.compile(r"^\|\s*(T-\d{3})\s*\|")
NFR_RE = re.compile(r"^\|\s*(NFR-\d+\.\d+)\s*\|")
CREATE_TABLE_RE = re.compile(r"create table\s+([a-z_][a-z0-9_]*)", re.IGNORECASE)
MD_LINK_RE = re.compile(r"\[[^\]]*\]\(([^)\s]+)\)")
H1_RE = re.compile(r"^# \S")


@dataclass
class Finding:
    severity: str
    path: str
    line: int
    message: str

    def __str__(self) -> str:
        where = f"{self.path}:{self.line}" if self.line else self.path
        return f"  {self.severity:<5} {where}  {self.message}"


@dataclass
class Report:
    name: str
    findings: list[Finding] = field(default_factory=list)
    checks: int = 0

    def add(self, severity: str, path: str | Path, line: int, message: str) -> None:
        self.findings.append(Finding(severity, str(path), line, message))

    def error(self, path, line, message) -> None:
        self.add(ERROR, path, line, message)

    def warn(self, path, line, message) -> None:
        self.add(WARN, path, line, message)

    def counted(self) -> None:
        self.checks += 1

    @property
    def errors(self) -> int:
        return sum(1 for f in self.findings if f.severity == ERROR)

    @property
    def warnings(self) -> int:
        return sum(1 for f in self.findings if f.severity == WARN)

    def emit(self) -> int:
        status = "PASS" if self.errors == 0 else "FAIL"
        print(f"[{status}] {self.name}: {self.checks} checks, "
              f"{self.errors} errors, {self.warnings} warnings")
        for finding in self.findings:
            print(finding)
        return 0 if self.errors == 0 else 1


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def numbered_lines(path: Path) -> list[tuple[int, str]]:
    return list(enumerate(read(path).splitlines(), start=1))


def md_files(root: Path) -> list[Path]:
    skip = {".git", "node_modules", "bin", "obj", ".vs", "dist", "artifacts"}
    return sorted(
        p for p in root.rglob("*.md")
        if not any(part in skip for part in p.parts)
    )


def rel(path: Path, root: Path) -> str:
    return str(path.relative_to(root)).replace("\\", "/")


def cells(line: str) -> list[str]:
    """Split a markdown table row into stripped cells."""
    return [c.strip() for c in line.strip().strip("|").split("|")]


def links_in(text: str) -> list[tuple[int, str]]:
    out: list[tuple[int, str]] = []
    for number, line in enumerate(text.splitlines(), start=1):
        for match in MD_LINK_RE.finditer(line):
            out.append((number, match.group(1)))
    return out


def resolve_link(source: Path, target: str) -> Path | None:
    """Return the local file a link points at, or None when it is external."""
    if target.startswith(("http://", "https://", "mailto:", "//", "#")):
        return None
    clean = target.split("#", 1)[0].split("?", 1)[0].strip()
    if not clean:
        return None
    return (source.parent / clean).resolve()


def hours_of(cell: str) -> int | None:
    match = re.search(r"(\d+)\s*h", cell)
    return int(match.group(1)) if match else None


def ceiling_points(hours: int) -> int:
    """The declared scale: 1 h = 1 point, 3 h = 2 points, 8 h = 3 points."""
    if hours <= 1:
        return 1
    if hours <= 3:
        return 2
    return 3


def openapi_operations(text: str) -> set[tuple[str, str]]:
    """(METHOD, path) pairs from the OpenAPI document, read without a YAML parser."""
    operations: set[tuple[str, str]] = set()
    current: str | None = None
    for line in text.splitlines():
        path_match = re.match(r"^  (/\S*):\s*$", line)
        if path_match:
            current = path_match.group(1)
            continue
        if line.startswith("  ") and not line.startswith("    "):
            current = None
            continue
        method_match = re.match(r"^    (get|post|put|patch|delete):\s*$", line)
        if method_match and current:
            operations.add((method_match.group(1).upper(), current))
    return operations


OP_IN_BACKTICKS = re.compile(r"`(GET|POST|PUT|PATCH|DELETE)\s+(/\S*)`")


def operations_in(text: str) -> set[tuple[str, str]]:
    return {(m.group(1), m.group(2)) for m in OP_IN_BACKTICKS.finditer(text)}
