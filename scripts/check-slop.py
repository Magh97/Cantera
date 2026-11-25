"""Machine check for the prohibitions in docs/DESIGN-SYSTEM.md section 11.

The rules live in docs/prohibitions.lint.json so the document and the check cannot
drift apart. `gate` rules fail the run; `advisory` rules only report.

Usage: python check-slop.py [root]
"""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path

SCANNED_SUFFIXES = {".css", ".ts", ".tsx", ".html", ".svg"}
SKIP_DIRECTORIES = {"node_modules", "dist", ".git", "bin", "obj", "artifacts"}


def main(root: Path) -> int:
    rules_path = root / "docs" / "prohibitions.lint.json"
    if not rules_path.is_file():
        print(f"[FAIL] the rules file is missing: {rules_path}")
        return 1

    rules = json.loads(rules_path.read_text(encoding="utf-8"))["rules"]
    compiled = [(rule, re.compile(rule["pattern"])) for rule in rules]

    scanned = 0
    failures = 0
    advisories = 0

    for source in sorted((root / "web" / "src").rglob("*")):
        if source.is_dir() or source.suffix not in SCANNED_SUFFIXES:
            continue
        if any(part in SKIP_DIRECTORIES for part in source.parts):
            continue

        scanned += 1
        for number, line in enumerate(source.read_text(encoding="utf-8").splitlines(), start=1):
            for rule, pattern in compiled:
                if not pattern.search(line):
                    continue
                where = f"{source.relative_to(root)}:{number}"
                if rule["severity"] == "gate":
                    failures += 1
                    print(f"  ERROR {where}  {rule['id']}: {rule['message']}")
                else:
                    advisories += 1
                    print(f"  WARN  {where}  {rule['id']}: {rule['message']}")

    status = "PASS" if failures == 0 else "FAIL"
    print(f"[{status}] anti-slop: {len(rules)} rules over {scanned} files, "
          f"{failures} errors, {advisories} warnings")

    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main(Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()))
