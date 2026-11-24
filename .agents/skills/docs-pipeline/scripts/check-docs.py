"""Gate 1 of 4 - completeness.

A document set is complete when every promised document exists, every link
lands on a file, every file announces itself with one H1, and no document is
left unreachable from the set.

Usage: python check-docs.py [root]
"""

from __future__ import annotations

import sys
from pathlib import Path

from _common import ERROR, H1_RE, Report, links_in, md_files, read, rel, resolve_link

PROMISED_ROOT = ["README.md", "ONBOARDING.md", "CHANGELOG.md", "index.md"]


def strip_fences(text: str) -> str:
    """Drop fenced code blocks: a shell comment is not a heading."""
    out: list[str] = []
    inside = False
    for line in text.splitlines():
        if line.lstrip().startswith("```"):
            inside = not inside
            out.append("")
            continue
        out.append("" if inside else line)
    return "\n".join(out)


def run(root: Path, report: Report | None = None) -> Report:
    report = report or Report("completeness")

    for name in PROMISED_ROOT:
        report.counted()
        if not (root / name).is_file():
            report.error(name, 0, "root document promised by the set is missing")

    readme = root / "README.md"
    promised: set[str] = set()
    if readme.is_file():
        for _number, target in links_in(read(readme)):
            resolved = resolve_link(readme, target)
            if resolved and resolved.is_relative_to(root) and resolved.suffix == ".md":
                promised.add(rel(resolved, root))
    for name in sorted(promised):
        report.counted()
        if not (root / name).is_file():
            report.error("README.md", 0, f"documentation set promises {name}, which is missing")

    files = md_files(root)
    inbound: dict[str, int] = {rel(p, root): 0 for p in files}

    for path in files:
        name = rel(path, root)
        text = read(path)
        report.counted()
        h1 = [line for line in strip_fences(text).splitlines() if H1_RE.match(line)]
        if len(h1) != 1:
            report.error(name, 0, f"expected exactly one H1, found {len(h1)}")

        for number, target in links_in(text):
            resolved = resolve_link(path, target)
            if resolved is None:
                continue
            report.counted()
            if not resolved.exists():
                report.error(name, number, f"link target does not exist: {target}")
            elif resolved.is_relative_to(root) and resolved.suffix == ".md":
                key = rel(resolved, root)
                if key in inbound and resolved != path:
                    inbound[key] += 1

    for name, count in sorted(inbound.items()):
        report.counted()
        if count == 0 and name not in PROMISED_ROOT:
            report.warn(name, 0, "orphan: no other document links here")

    return report


if __name__ == "__main__":
    sys.exit(run(Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()).emit())
