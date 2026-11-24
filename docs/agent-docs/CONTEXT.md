# CONTEXT

Read this first. Project, actors, stack, structure, entry points.

## Project
Cantera: recruitment system for a company. Covers the path from a headcount request (new position or replacement after a termination) to a filled vacancy: catalogs, publication, CV intake, intake questionnaire with dependent questions, screening, interviews, offer, registered contract. Sold as a perpetual licence; single-tenant on-premise first, hosted multi-tenant at v1.0. One part-time author.

Preview release: v0.1 is the request path; the build plan covers 0.0.1 through 0.1.3.

## Actors
| Actor | Access |
|-------|--------|
| Solicitante | Creates a request, for self or a direct report |
| Aprobador | Level 1 (direct manager) or level 2 (direction) decision |
| Reclutador | Catalogs, vacancies, intake, screening, interviews, offer, contract |
| Entrevistador | Interview feedback only |
| Dirección | Read reports, approve level 2 |
| Administrador | Users, settings, licence, audit, retention |

Candidates never authenticate. They send a CV to a mailbox and receive email. There is no candidate route, no candidate session, no candidate consent flow beyond the recorded notice.

## Stack
.NET 10 (ASP.NET Core, EF Core, Npgsql) + React 19 + Vite + TypeScript + PostgreSQL 18. One self-contained binary serves API and SPA; `--worker` runs the scheduled jobs. No Docker on the client host. No broker, no Redis, no websocket.

## Structure
```
src/Cantera.Api/          endpoints, middleware
src/Cantera.Domain/       entities, state machines, invariants
src/Cantera.Application/  use cases, validators, ports
src/Cantera.Infrastructure/ EF Core, storage, mail, licensing
src/Cantera.Worker/       same binary, --worker
web/src/                  routes, components, styles, api client
tests/                    unit, integration, contract, e2e
docs/                     this set
```

## Read order
1. `docs/REQUIREMENTS.md` — the spine, 143 IDs
2. `docs/ARCHITECTURE.md` — modules and state machines
3. `docs/SCHEMA.md` — 44 tables and the isolation policy
4. `docs/SPEC.md` — rules RN-01 to RN-65
5. `docs/API.md` — 118 operations
6. `docs/TASKS.md` — what to build next

## Entry points
| Need | File |
|------|------|
| Add an endpoint | `docs/agent-docs/PATTERNS.md` section 1 |
| Add a migration | `docs/agent-docs/PATTERNS.md` section 2 |
| Add a screen | `docs/agent-docs/PATTERNS.md` section 3, then `docs/DESIGN-SYSTEM.md` |
| Find why a decision exists | `docs/adr/README.md` |
| Operate an install | `docs/OPERATIONS.md` |

The rest of this folder, in the order an agent usually needs it: [`STACK.md`](STACK.md) (versions and commands), [`RULES.md`](RULES.md) (hard constraints), [`ARCHITECTURE.md`](ARCHITECTURE.md) (modules and boundaries, condensed), [`SCHEMA.md`](SCHEMA.md) (tables and isolation), [`API.md`](API.md) (operations, condensed), [`PATTERNS.md`](PATTERNS.md) (how to add an endpoint, a migration, a screen, a rule), [`DESIGN.md`](DESIGN.md) (tokens and prohibitions, condensed), [`WORKFLOWS.md`](WORKFLOWS.md) (the loops that keep the set consistent).
