# Onboarding

How to work on this design, and how to resume it after two weeks away.

**Related:** [`README.md`](README.md) · [`docs/SCAFFOLD.md`](docs/SCAFFOLD.md) · [`docs/TASKS.md`](docs/TASKS.md)

---

## 1. In five minutes

| Step | Command or action |
| :--- | :--- |
| 1 | Read [`README.md`](README.md). It is the thesis in one page |
| 2 | Read [`docs/ACLARACIONES.md`](docs/ACLARACIONES.md). It is why every other document looks the way it does |
| 3 | Read [`docs/REQUIREMENTS.md`](docs/REQUIREMENTS.md) section by section until the 17 module names mean something |
| 4 | Open [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) and follow the module graph |
| 5 | Run the four checks and confirm they pass before changing anything |

## 2. Reading order by intent

| If you want to… | Read |
| :--- | :--- |
| Understand the product | `README.md` → `REQUIREMENTS.md` → `ROADMAP.md` |
| Understand a rule | `SPEC.md` (rules `RN-01` to `RN-60`) |
| Understand a failure | `FLOWS.md`, the failure table under each sequence |
| Change a screen | `UI.md` → `DESIGN-SYSTEM.md` (tokens and prohibitions) |
| Change the data model | `SCHEMA.md` → `TRACEABILITY.md` → the ADRs it cites |
| Start coding | `SCAFFOLD.md` → `TASKS.md` → `DEPENDENCIAS.md` |
| Operate an install | `OPERATIONS.md` → `SECURITY.md` declared gaps |

## 3. Repository commands

```bash
# Documentation gates
python .agents/skills/docs-pipeline/scripts/run-all.py .

# Individual gates, when one fails and the output is not enough
python .agents/skills/docs-pipeline/scripts/check-docs.py .
python .agents/skills/docs-pipeline/scripts/check-traceability.py .
python .agents/skills/docs-pipeline/scripts/check-consistency.py .
python .agents/skills/docs-pipeline/scripts/check-tasks.py .
```

The implementation commands do not exist yet. They are listed in [`docs/SCAFFOLD.md`](docs/SCAFFOLD.md) section 4 and become real with T-001.

## 4. The rules of this repository

| Rule | Consequence of breaking it |
| :--- | :--- |
| A requirement gets an ID before it is written anywhere else | Nothing can reference it and traceability becomes retroactive guesswork |
| An accepted ADR is superseded, never edited | The reasoning history is destroyed |
| Money is `numeric(19,4)`, time is `timestamptz` in UTC | Rounding and DST bugs that surface months later |
| A tenant filter is in the query **and** in the policy | One missing filter is a cross-tenant leak |
| A task is at most 8 hours including tests and QA | A day becomes three and the plan stops being a plan |
| A document that changes moves to `docs/archive/` | The question "why did this change?" loses its answer |

## 5. Language split

| Surface | Language |
| :--- | :--- |
| README, ARCHITECTURE, API, SCHEMA, ADRs, agent-docs, DESIGN-SYSTEM, UI, SECURITY, FLOWS, SPEC, TRACEABILITY, GLOSSARY, NFR | English |
| ACLARACIONES, TASKS, RIESGOS, DEPENDENCIAS, SCAFFOLD | Spanish |
| UI copy and domain terms | Spanish (Mexico) |
| Code identifiers and database names | English |

The split is by reader, not by taste. A working document is read by the author; a design document is read by a reviewer or a model.

## 6. Resuming after a break

| Question | Where the answer lives |
| :--- | :--- |
| What was decided and why? | `docs/ACLARACIONES.md`, the register and the open items with dates |
| What is next? | `docs/TASKS.md`, the first task whose dependency is done |
| What is blocked? | `docs/RIESGOS.md`, the five that matter |
| What is not built on purpose? | `REQUIREMENTS.md` declared exclusions and `SECURITY.md` declared gaps |
| What did I believe that turned out false? | `ACLARACIONES.md` section 1.3, the arithmetic that did not fit |

## 7. Conventions for a new document

1. Add the file under `docs/` and link it from `README.md` and from `docs/` neighbours that need it.
2. If it introduces a requirement, it gets an ID and a row in `TRACEABILITY.md`.
3. If it introduces a decision, it gets an ADR with the rejected alternatives.
4. Run the four gates before committing.
5. Commit as `docs(<project>): <what changed>`, with the reason in the body, not the diff.
