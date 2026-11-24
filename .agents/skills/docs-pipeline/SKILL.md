# docs-pipeline

The four gates that keep the documentation set honest. Run them before every commit that touches `docs/`, and in CI.

## Run

```bash
python .agents/skills/docs-pipeline/scripts/run-all.py .
```

Exit code `0` only when no `ERROR` exists. Warnings never fail the build.

| Gate | Script | Proves |
| :--- | :--- | :--- |
| Completeness | `check-docs.py` | Every promised document exists, every link lands on a file, every file has one H1 |
| Traceability | `check-traceability.py` | Every requirement has a row, every endpoint is in the contract, every named table is in `SCHEMA.md` |
| Cross-consistency | `check-consistency.py` | Every declared number equals the set it describes, computed from the sources |
| Task arithmetic | `check-tasks.py` | Coverage table equals task rows, the point scale holds, no task above 8 h, dependencies acyclic |

## Rule

A gate that is skipped is a gate that lies. If a finding is wrong, fix the script or fix the document; never the threshold.
