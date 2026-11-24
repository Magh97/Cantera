# RULES

Hard constraints. Each one has a failure behind it.

## Data
| Rule | Failure if broken |
|------|-------------------|
| `tenant_id` on every table, RLS policy on every table | Cross-tenant leak |
| Set `app.tenant_id` with `set local` in every transaction, including jobs | A job reads every tenant |
| `uuid` UUIDv7 generated in the application | Index fragmentation or enumerable IDs |
| Money is `numeric(19,4)`, serialised as a string | Rounding in a salary comparison |
| Time is `timestamptz` in UTC; business days use the tenant calendar | SLA off by a day at DST |
| No `UPDATE` or `DELETE` on `audit_log` | The evidence loses its meaning |

## Domain
| Rule | Failure if broken |
|------|-------------------|
| A stage move not in the transition table is rejected | A candidate skips an interview |
| Rejection requires a reason code | The rejection report is empty |
| Knockout fails the screening result; red flag does not | A "no certifications" answer rejects a good developer |
| Dependent question stores no answer when its condition is false | Stale answers reappear |
| Contract registration requires every required document | A contract closes with a missing tax record |
| Contract `start_date >= signature_date` | A start date before the signature |
| Offer outside the band needs an Aprobador and a reason | The band becomes decoration |
| Termination requires type, non-future date and reason | A "baja" with no cause |

## Process
| Rule | Failure if broken |
|------|-------------------|
| The OpenAPI contract changes in the same commit as the endpoint | Client and server drift |
| A requirement gets an ID before it is referenced | Traceability becomes guesswork |
| An accepted ADR is superseded, never edited | Reasoning history destroyed |
| A task is at most 8 h including tests and QA | A day becomes three |
| Every new table gets an isolation test | The leak is found by a client |

## Never
- Emit a generic error ("algo salió mal"): return `code` + `correlationId`.
- Log an email, phone or full name.
- Add a colour, radius or duration outside `docs/DESIGN-SYSTEM.md`.
- Implement an endpoint absent from `docs/api/openapi.yaml`.
- Add a candidate-facing route.
- Store a salary or national ID in the staff roster.
