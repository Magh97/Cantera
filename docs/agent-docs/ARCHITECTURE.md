# ARCHITECTURE

Modular monolith. One binary, one database, one schema.

## Module graph (arrows = may call)
```
TEN -> (none)
IAM -> TEN
AUD -> TEN
SYS -> TEN
ORG -> TEN, AUD, IAM
TPL -> TEN, ORG, AUD
REQ -> TEN, ORG, TPL, AUD, IAM
JOB -> TEN, REQ, TPL, ORG, AUD
CVS -> TEN, JOB, TPL, AUD
CAN -> TEN, CVS, JOB, AUD
SCR -> TEN, CAN, TPL, JOB, AUD
PIP -> TEN, SCR, JOB, CAN, AUD
ITV -> TEN, PIP, IAM, AUD
OFF -> TEN, ITV, PIP, TPL, IAM, AUD
CTR -> TEN, OFF, PIP, TPL, CAN, AUD
NOT -> TEN, every module that raises an event (one way)
RPT -> TEN, read-only over every module's tables
```
Enforced by a reflection test: a module may not reference another module's EF entity, and may not reach upward.

## Layers
```
Api -> Application -> Domain
Infrastructure -> Application ports, Domain
```
`Api` never uses `Infrastructure`. `Domain` references nothing. A handler uses `DbContext` directly; there is no repository layer.

## State machines
### headcount_request
`draft -> pending_approval -> approved -> filled`
`pending_approval -> rejected -> pending_approval` (resubmit, round + 1)
`pending_approval -> cancelled`, `approved -> cancelled` (no vacancy)

### vacancy
`open <-> paused`, `open|paused -> closed_abandoned`, `open -> closed_filled` (openings 0)

### application
`recepcion -> filtro -> entrevista -> finalista -> oferta -> contratado`
`any active -> rechazado | retirado`; `rechazado|retirado -> previous stage` (reopen)
`contratado` terminal

### offer
`draft -> extended -> accepted | declined | expired`

## Cross-cutting
| Concern | Mechanism |
|---------|-----------|
| Tenancy | Session -> `set local app.tenant_id` -> RLS |
| Auth | Bearer JWT 8 h, rotating refresh, 5 fixed roles |
| Audit | In-transaction writer, DB trigger blocks edit |
| Files | `IStorage`: `Put`, `OpenRead`, `Delete`; hash is identity |
| Mail | Outbox row in the business transaction, worker sends |
| Errors | `{ code, message, field?, correlationId }`, status derived from family |
| Jobs | Same binary `--worker`, PostgreSQL advisory lock per job |

## Scheduled jobs
| Job | Interval |
|-----|----------|
| Mailbox poll | 2 min |
| Outbox sender | 30 s |
| Offer expiry | 1 h |
| Retention sweep | daily 03:00 |
| Backup | daily, configured hour |
