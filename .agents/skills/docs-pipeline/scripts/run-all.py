"""Run the four documentation gates.

    python .agents/skills/docs-pipeline/scripts/run-all.py .

Exit code 0 only when completeness, traceability, cross-consistency and task
arithmetic all pass. The floor, not the verdict.

Usage: python run-all.py [root]
"""

from __future__ import annotations

import importlib.util
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))


def load(filename: str):
    spec = importlib.util.spec_from_file_location(filename.replace("-", "_").removesuffix(".py"), HERE / filename)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


check_docs = load("check-docs.py")
check_traceability = load("check-traceability.py")
check_consistency = load("check-consistency.py")
check_tasks = load("check-tasks.py")

GATES = (
    ("completeness", check_docs.run),
    ("traceability", check_traceability.run),
    ("cross-consistency", check_consistency.run),
    ("task arithmetic", check_tasks.run),
)


def main(root: Path) -> int:
    started = time.perf_counter()
    failures = 0
    totals = [0, 0]
    for name, gate in GATES:
        report = gate(root)
        failures += report.emit()
        totals[0] += report.errors
        totals[1] += report.warnings
        print()

    elapsed = time.perf_counter() - started
    verdict = "PASS" if failures == 0 else "FAIL"
    print(f"[{verdict}] four gates: {totals[0]} errors, {totals[1]} warnings, {elapsed:.2f}s")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main(Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()))
