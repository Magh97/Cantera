"""Gate 4 of 4 - task arithmetic.

A plan is a plan only if its numbers add up: the coverage table agrees with the
task rows, the point scale is applied without exceptions, no task exceeds the
8-hour ceiling, and the dependency graph is acyclic.

Usage: python check-tasks.py [root]
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

from _common import TASK_RE, Report, ceiling_points, cells, hours_of, numbered_lines, read

COVERAGE_RE = re.compile(r"^\|\s*(\d+\.\d+\.\d+)\s*\|\s*(\d+)\s*\|\s*(\d+)\s*\|\s*(\d+)\s*h\s*\|\s*(\d+)\s*\|")
SECTION_RE = re.compile(r"^## (\d+\.\d+\.\d+) \u2014")
WAVE_RE = re.compile(r"\*\*Totales de la ola:\*\*\s*(\d+)\s*tareas\s*·\s*(\d+)\s*h\s*·\s*(\d+)")
REQUISITOS_RE = re.compile(r"^\*\*Requisitos:\*\*\s*(.+)$")


def run(root: Path, report: Report | None = None) -> Report:
    report = report or Report("tasks")
    path = root / "docs" / "TASKS.md"

    coverage: dict[str, tuple[int, int, int, int]] = {}
    sections: dict[str, int] = {}
    tasks: dict[str, dict] = {}
    order: list[str] = []
    req_sets: dict[str, list[str]] = {}
    wave: tuple[int, int, int] | None = None

    for number, line in numbered_lines(path):
        if match := COVERAGE_RE.match(line):
            release, reqs, tasks_n, hours, points = match.groups()
            coverage[release] = (int(reqs), int(tasks_n), int(hours), int(points))
            continue
        if match := SECTION_RE.match(line):
            current_section = match.group(1)
            sections[current_section] = number
            continue
        if match := WAVE_RE.search(line):
            wave = tuple(int(g) for g in match.groups())
            continue
        if match := REQUISITOS_RE.match(line):
            req_sets[current_section] = re.findall(r"[A-Z]{3}-\d{2}", match.group(1))
            continue
        if match := TASK_RE.match(line):
            row = cells(line)
            if len(row) != 9:
                report.error("docs/TASKS.md", number, f"{match.group(1)} has {len(row)} cells, expected 9")
                continue
            ident, title, description, traza, release, hours_cell, points_cell, depends, done = row
            order.append(ident)
            tasks[ident] = {
                "line": number, "date": number, "release": release,
                "hours": hours_of(hours_cell), "points": points_cell,
                "depends": depends, "done": done, "traza": traza, "description": description,
            }
            continue

    for ident in order:
        task = tasks[ident]
        line = task["line"]
        report.counted()
        if not task["description"]:
            report.error("docs/TASKS.md", line, f"{ident} has no description")

        report.counted()
        if not task["done"] or task["done"] in {"\u2014", "-"}:
            report.error("docs/TASKS.md", line, f"{ident} has no completion criterion")

        report.counted()
        hours = task["hours"]
        if hours is None:
            report.error("docs/TASKS.md", line, f"{ident} has no hours")
        elif hours > 8:
            report.error("docs/TASKS.md", line, f"{ident} is {hours} h, above the 8 h ceiling")

        report.counted()
        try:
            points = int(task["points"])
        except ValueError:
            report.error("docs/TASKS.md", line, f"{ident} has a non-integer point value")
            points = None
        if points is not None and hours is not None and points != ceiling_points(hours):
            report.error("docs/TASKS.md", line,
                         f"{ident} is {hours} h and {points} points, the scale says {ceiling_points(hours)}")

        report.counted()
        if task["release"] not in coverage:
            report.error("docs/TASKS.md", line, f"{ident} belongs to {task['release']}, absent from the coverage table")

        for dependency in re.findall(r"T-\d{3}", task["depends"]):
            report.counted()
            if dependency == ident:
                report.error("docs/TASKS.md", line, f"{ident} depends on itself")
            elif dependency not in tasks:
                report.error("docs/TASKS.md", line, f"{ident} depends on {dependency}, which does not exist")
            elif tasks[dependency]["line"] > line:
                report.error("docs/TASKS.md", line,
                             f"{ident} depends on {dependency}, which is defined later in the file")

    for release, (_reqs, expected_tasks, expected_hours, expected_points) in coverage.items():
        rows = [t for t in tasks.values() if t["release"] == release]
        report.counted()
        if not rows:
            report.error("docs/TASKS.md", 0, f"{release} is marked complete and has no task rows")
            continue
        actual = (len(rows),
                  sum(t["hours"] or 0 for t in rows),
                  sum(int(t["points"]) for t in rows if str(t["points"]).isdigit()))
        declared = (expected_tasks, expected_hours, expected_points)
        report.counted()
        if actual != declared:
            report.error("docs/TASKS.md", 0,
                         f"{release} coverage says {declared} (tasks, hours, points) and rows say {actual}")

        report.counted()
        if release not in sections:
            report.error("docs/TASKS.md", 0, f"{release} has a coverage row and no section")

        if release in req_sets:
            report.counted()
            if len(req_sets[release]) != coverage[release][0]:
                report.error("docs/TASKS.md", sections[release],
                             f"{release} lists {len(req_sets[release])} requirements "
                             f"and the coverage table declares {coverage[release][0]}")

    for release, line in sections.items():
        report.counted()
        if release not in coverage:
            report.error("docs/TASKS.md", line, f"{release} has a section and no coverage row")

    if wave:
        total_tasks = len(tasks)
        total_hours = sum(t["hours"] or 0 for t in tasks.values())
        total_points = sum(int(t["points"]) for t in tasks.values() if str(t["points"]).isdigit())
        report.counted()
        if (total_tasks, total_hours, total_points) != wave:
            report.error("docs/TASKS.md", 0,
                         f"wave total says {wave} and rows say "
                         f"{(total_tasks, total_hours, total_points)}")

    report.counted()
    if cycle := find_cycle(tasks):
        report.error("docs/TASKS.md", 0, f"dependency cycle: {' -> '.join(cycle)}")

    return report


def find_cycle(tasks: dict[str, dict]) -> list[str]:
    state: dict[str, int] = {}

    def visit(node: str, stack: list[str]) -> list[str] | None:
        if state.get(node) == 1:
            return stack[stack.index(node):] + [node]
        if state.get(node) == 2:
            return None
        state[node] = 1
        for dependency in re.findall(r"T-\d{3}", tasks.get(node, {}).get("depends", "")):
            if dependency in tasks and (found := visit(dependency, stack + [node])):
                return found
        state[node] = 2
        return None

    for ident in tasks:
        if found := visit(ident, []):
            return found
    return []


if __name__ == "__main__":
    sys.exit(run(Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()).emit())
