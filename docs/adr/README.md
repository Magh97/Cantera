# Architecture decision records

One file per decision. An accepted ADR is never edited; a decision that changes is superseded by a new ADR that references it.

| ADR | Title | Status |
| :--- | :--- | :--- |
| [0001](0001-stack-dotnet-react-postgres.md) | .NET 10, React 19 and PostgreSQL | Accepted |
| [0002](0002-tenancy-single-schema-rls.md) | One schema, `tenant_id` and row-level security | Accepted |
| [0003](0003-contract-as-recorded-evidence.md) | A signed contract is recorded evidence, not an electronic signature | Accepted |
| [0004](0004-publication-recorded-not-pushed.md) | Publication is rendered and recorded, not pushed through job-board APIs | Accepted |
| [0005](0005-licensing-offline.md) | Offline licence, no phone-home | Accepted |
| [0006](0006-modular-monolith.md) | Modular monolith, one process and one database | Accepted |
| [0007](0007-uuidv7-money-and-time.md) | UUIDv7, numeric money and UTC instants | Accepted |
| [0008](0008-questionnaire-captured-by-recruiter.md) | The recruiter captures the intake questionnaire | Accepted |
| [0009](0009-staff-roster-not-hr-master.md) | A minimal staff roster, not an HR master | Accepted |

## When an ADR is required

| Trigger | Example |
| :--- | :--- |
| A decision that is expensive to reverse | The stack, the tenancy model, the identifier type |
| A decision with a rejected alternative that someone will propose again | Offline licensing, no job-board API |
| A boundary of the product | No candidate accounts, no payroll |
| A declared gap with a residual risk | A control that is not implemented and why |

A note in a pull request is not an ADR. If the reasoning matters in six months, it needs a file with a number.

To write one, copy [`template.md`](template.md) and give it the next number.
