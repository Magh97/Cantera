#!/usr/bin/env python3
"""NFR-8.1 ratchet: merge the Cobertura files of every integration chunk and fail below a floor.

The thresholds in `thresholds.json` are the measured line coverage of the critical paths
(Application and Domain). A change that drops one of them below its floor fails the run, so
coverage can only move up; raising a floor is a deliberate edit of the file.

    python3 scripts/coverage/check.py artifacts/coverage
"""
from __future__ import annotations

import json
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


def local(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def children(element: ET.Element, name: str) -> list[ET.Element]:
    return [child for child in element if local(child.tag) == name]


def main() -> int:
    results = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("artifacts/coverage")
    thresholds_path = (
        Path(sys.argv[2])
        if len(sys.argv) > 2
        else Path(__file__).with_name("thresholds.json")
    )

    thresholds = json.loads(thresholds_path.read_text(encoding="utf-8"))["assemblies"]
    files = sorted(results.rglob("coverage.cobertura.xml"))

    if not files:
        print(f"No coverage.cobertura.xml under {results}.", file=sys.stderr)
        return 1

    # A line appears in every chunk that executes it. Merging by max hits keeps a line covered
    # when any chunk reached it, which is what the suite as a whole covers.
    lines: dict[tuple[str, str, int], int] = {}

    for file in files:
        try:
            tree = ET.parse(file)
        except ET.ParseError as failure:
            print(f"Skipping {file}: {failure}", file=sys.stderr)
            continue

        for package in children(tree.getroot(), "packages"):
            for package_row in children(package, "package"):
                assembly = package_row.get("name")

                if assembly not in thresholds:
                    continue

                for classes in children(package_row, "classes"):
                    for class_row in children(classes, "class"):
                        filename = class_row.get("filename") or class_row.get("name") or ""

                        for line_list in children(class_row, "lines"):
                            for line in children(line_list, "line"):
                                number = int(line.get("number", "0"))
                                hits = int(float(line.get("hits", "0")))
                                key = (assembly, filename, number)
                                lines[key] = max(lines.get(key, 0), hits)

    measured: dict[str, dict[str, object]] = {}
    failed = False

    print(f"Coverage ratchet over {len(files)} Cobertura file(s) (line):")

    for assembly in sorted(thresholds):
        floor = float(thresholds[assembly])
        entries = [hits for (name, _file, _line), hits in lines.items() if name == assembly]
        total = len(entries)
        covered = sum(1 for hits in entries if hits > 0)
        percent = round(covered * 100.0 / total, 1) if total else 0.0
        ok = total > 0 and percent >= floor
        failed = failed or not ok

        measured[assembly] = {
            "covered": covered,
            "total": total,
            "percent": percent,
            "floor": floor,
            "ok": ok,
        }

        print(
            f"  {assembly:<22} {covered:>6}/{total:<6} {percent:>6.1f}%  floor {floor:.1f}%  "
            + ("ok" if ok else "FAILED")
        )

    (results / "summary.json").write_text(
        json.dumps(measured, indent=2) + "\n", encoding="utf-8"
    )

    print("Coverage ratchet: " + ("pass" if not failed else "FAIL"))
    return 0 if not failed else 1


if __name__ == "__main__":
    sys.exit(main())
