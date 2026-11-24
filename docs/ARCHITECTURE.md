# Architecture

A modular monolith: one deployable, seventeen modules with enforced boundaries, one PostgreSQL database with row-level isolation. No message broker, no queue server, no second process except the scheduled worker.

**Related:** [`SCHEMA.md`](SCHEMA.md) · [`API.md`](API.md) · [`SECURITY.md`](SECURITY.md) · [`FLOWS.md`](FLOWS.md) · [`SPEC.md`](SPEC.md) · ADR [`0001`](adr/0001-stack-dotnet-react-postgres.md), [`0002`](adr/0002-tenancy-single-schema-rls.md), [`0006`](adr/0006-modular-monolith.md)

---

## 1. System context

```
                        +---------------------------+
                        |  Solicitante (jefe)       |
                        |  Aprobador (dirección)    |
                        |  Reclutador (RRHH)        |
                        |  Entrevistador            |
                        |  Administrador            |
                        +-------------+-------------+
                                      |
                                 HTTPS (LAN)
                                      |
+---------------------------+   +-----v----------------------+   +---------------------+
|  Buzón de CVs (IMAP)      |-->|  Cantera                   |-->|  SMTP del cliente    |
|  cuenta dedicada          |   |  single-tenant on-premise  |   |  correo saliente     |
+---------------------------+   |  or hosted multi-tenant    |   +---------------------+
                                +-----+-----------+----------+
                                      |           |
                            +---------v--+   +----v-------------+
                            | PostgreSQL |   | Object storage   |
                            | 18 + RLS   |   | local disk / S3  |
                            +------------+   +------------------+
```

**Candidates are not inside the boundary.** They send a CV to a mailbox and receive email. They hold no account, no session and no route (P27, [`REQUIREMENTS.md`](REQUIREMENTS.md) CAN-09).

**No external job-board API is called.** Publication is rendered text plus a record of where it was posted (P35, ADR-0004).

## 2. Containers

| Container | Technology | Responsibility |
| :--- | :--- | :--- |
| `api` | ASP.NET Core 10, self-contained binary | HTTP surface, application use cases, domain rules, EF Core persistence |
| `worker` | Same binary, second entry point (`--worker`) | IMAP polling, retention sweep, offer expiry, notification retry, nightly backup trigger |
| `web` | React 19 + Vite, static files served by `api` | Operator interface, one SPA per tenant |
| `db` | PostgreSQL 18 | All state, row-level security, audit trigger |
| `storage` | Local volume (single-tenant) or S3-compatible (hosted) | CVs, contracts, hiring documents, generated letters |

One binary serves the SPA and the API. The worker is the same binary started with a flag, so an install is one executable and one service registration (NFR-8.4).

## 3. Module dependency graph

Arrows read "may call". A module never calls upward, and never reaches another module's tables.

```
                    +-------------------------------+
                    |            TEN                |  tenant, settings, license
                    +---------------+---------------+
                                    |
          +-------------------------+--------------------------+
          |                         |                          |
       +--v--+                   +--v--+                    +--v--+
       | IAM |                   | AUD |                    | SYS |
       +--+--+                   +-----+                    +-----+
          |
    +-----+------+-----------------+------------------+
    |            |                 |                  |
 +--v--+      +--v--+           +--v--+            +--v--+
 | ORG |      | TPL |           | NOT |            | RPT |
 +--+--+      +--+--+           +-----+            +-----+
    |            |
    +-----+------+
          |
       +--v--+
       | REQ |  headcount request, approval
       +--+--+
          |
       +--v--+
       | JOB |  vacancy, publication
       +--+--+
          |
    +-----+------+
    |            |
 +--v--+      +--v--+
 | CVS |      | PIP |  pipeline, stages, application
 +--+--+      +--+--+
    |            |
 +--v--+      +--v--+
 | CAN |<-----| SCR |  intake questionnaire + screening
 +--+--+      +--+--+
    |            |
    |         +--v--+
    |         | ITV |  interviews
    |         +--+--+
    |            |
    |         +--v--+
    |         | OFF |  offer
    |         +--+--+
    |            |
    |         +--v--+
    +-------->| CTR |  contract, hiring documents
              +-----+
```

Rules enforced by test (NFR-8.5):

| Rule | Enforcement |
| :--- | :--- |
| A module references only modules below it in the graph | Static type-reference test over the assembly |
| No module references another module's EF entity | Reflection test over `DbContext` configuration |
| `TEN`, `IAM`, `AUD` and `SYS` are shared kernels: every module may use them, they use nobody | Same test, with the kernel list declared in one file |

## 4. Layers inside a module

| Layer | May reference | Never references |
| :--- | :--- | :--- |
| `Api` (endpoint definitions, request/response records) | Application | Infrastructure |
| `Application` (use cases, validators, ports) | Domain, kernel ports | EF Core, SMTP, file system |
| `Domain` (entities, state machines, invariants) | Nothing | Everything |
| `Infrastructure` (EF configuration, adapters) | Domain, Application ports | Api |

A use case is one public method on one handler. Handlers are registered in the module's `Add<Module>` extension; there is no generic repository and no unit-of-work abstraction beyond the EF transaction.

## 5. State machines

### 5.1 Headcount request

| From | Event | To | Guard |
| :--- | :--- | :--- | :--- |
| `draft` | `submit` | `pending_approval` | Budget, justification and template present |
| `pending_approval` | `approve` by level 1 | `pending_approval` | Actor is the position's direct manager |
| `pending_approval` | `approve` by level 2 | `approved` | Level 1 already approved |
| `pending_approval` | `reject` | `rejected` | Reason ≥ 10 characters |
| `pending_approval` | `cancel` | `cancelled` | Requester or administrator |
| `rejected` | `resubmit` | `pending_approval` | New approval round created |
| `approved` | `convert` | `approved` | Creates exactly one vacancy |
| `approved` | `cancel` | `cancelled` | No vacancy exists |
| `approved` | `fill` | `filled` | Vacancy closed at zero openings |

`filled` and `cancelled` are terminal. An illegal event returns `REQUEST_STATE_INVALID` with the current state in the payload.

### 5.2 Vacancy

| From | Event | To | Guard |
| :--- | :--- | :--- | :--- |
| `open` | `pause` | `paused` | Actor is Reclutador or Administrador |
| `paused` | `resume` | `open` | Request still approved |
| `open` | `close_filled` | `closed_filled` | Openings = 0 |
| `open` | `close_abandoned` | `closed_abandoned` | Reason required |
| `paused` | `close_abandoned` | `closed_abandoned` | Reason required |

### 5.3 Application

| From | Event | To | Guard |
| :--- | :--- | :--- | :--- |
| `recepcion` | `screen` | `filtro` | Screening result recorded |
| `filtro` | `schedule` | `entrevista` | At least one interview created |
| `entrevista` | `select` | `finalista` | Weighted score exists |
| `finalista` | `offer` | `oferta` | Offer created |
| `oferta` | `hire` | `contratado` | Contract registered |
| any active | `reject` | `rechazado` | Reason code required |
| any active | `withdraw` | `retirado` | Actor is Reclutador |
| `rechazado` | `reopen` | previous stage | Reason required |
| `retirado` | `reopen` | previous stage | Reason required |

The "any active" set is `recepcion`, `filtro`, `entrevista`, `finalista`, `oferta`. `contratado` is terminal.

### 5.4 Offer

| From | Event | To | Guard |
| :--- | :--- | :--- | :--- |
| `draft` | `extend` | `extended` | Salary inside the band, or override with reason |
| `extended` | `accept` | `accepted` | Not past expiry |
| `extended` | `decline` | `declined` | Evidence recorded |
| `extended` | `expire` | `expired` | Scheduled job past the expiry date |

## 6. Cross-cutting concerns

### 6.1 Tenant scope

Every request resolves a tenant from the authenticated session, or from the host header in hosted mode. The resolved `tenant_id` is set on the connection with `SET LOCAL app.tenant_id` inside the transaction, and every table carries a policy `USING (tenant_id = current_setting('app.tenant_id')::uuid)`. Application code also filters explicitly: RLS is the guarantee, not the only line of defence (NFR-4.4).

### 6.2 Authentication and roles

Bearer token, 8-hour lifetime, rotated refresh token, one role set per user from five fixed roles. Permission checks are endpoint metadata resolved against a matrix, not scattered `if` statements. A route without a declared role fails the inventory test (IAM-05).

### 6.3 Audit

`AUD` exposes one append-only writer. Domain modules call it inside the same transaction as the change; a failed audit write rolls the change back. The database rejects UPDATE and DELETE on `audit_log` (AUD-03).

### 6.4 Files

`IStorage` with three operations: `Put`, `OpenRead`, `Delete`. Keys are `{tenant}/{scope}/{sha256-prefix}/{name}`. The local adapter writes under a configured root outside the web root; the S3 adapter is used in hosted mode. The content hash is computed on write and stored; it is the identity used for deduplication (CVS-03) and tamper detection (CTR-05).

### 6.5 Notifications

`INotifier` receives a template key and a typed payload. The SMTP adapter renders and sends; the outbox row is written in the business transaction and sent by the worker. A send failure never rolls back the business change (NFR-3.4).

### 6.6 Errors

One error envelope: `code`, `message`, `field`, `correlationId`. Codes are permanent and enumerated in [`SPEC.md`](SPEC.md). HTTP status is derived from the code family, never chosen at the call site.

## 7. Scheduled work

| Job | Interval | Idempotency |
| :--- | :--- | :--- |
| Mailbox poll | 2 minutes | Message ID unique per tenant; a repeated message is skipped |
| Outbox sender | 30 seconds | Attempt counter, capped at three |
| Offer expiry | Hourly | Only `extended` offers past the date change |
| Retention sweep | Daily at 03:00 | Anonymizes once; a second run finds nothing |
| Backup | Daily at the configured hour | Overwrites the day's dump, prunes beyond 30 |

The worker takes a PostgreSQL advisory lock per job, so two instances never run the same job twice.

## 8. What is deliberately not here

| Absent | Why |
| :--- | :--- |
| Message broker | One process, one database; the outbox table is the queue |
| Redis | No shared cache need at the target scale (NFR-2.5) |
| Microservices | A single part-time author cannot operate a distributed system (ADR-0006) |
| GraphQL | The screens are known; a REST contract is smaller and testable |
| Background search engine | PostgreSQL full-text over candidate names and CV text is enough at 50,000 records |
| Kubernetes | Docker Compose for hosted mode, a Windows service or systemd unit on-premise |
