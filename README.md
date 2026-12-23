# Cantera

A recruitment system for companies and agencies that hire through an approval, not through an inbox. It covers the process from a request for a new position or a replacement of someone who left to the vacancy being filled — catalogs, publication, CV intake, a dependent questionnaire, screening, interviews, the offer and the registered contract — and, in agency mode, the submission of a candidate to a client, the placement and its fee. The interface is bilingual (Spanish/English) and the product ships with a standalone community site and a daily-refreshed demo tenant.

**Working name.** Cantera is the name used through this documentation. The name and its verification are recorded in [`docs/ACLARACIONES.md`](docs/ACLARACIONES.md) (P32).

---

## The thesis

Most recruitment tools model a candidate as a row that moves between columns. That breaks in two places: when the questions depend on the answers, and when someone asks who approved what.

So this design holds three things that the rest follows from:

1. **The questionnaire is a tree, not a form.** A question can depend on the answer to an earlier one, and the tree is evaluated in order. A Driver vacancy asks for a licence; a Developer vacancy asks for certifications; both come from the same versioned definition, and a knockout answer fails while a red-flag answer only marks.
2. **The process is a chain of evidence.** Every approval records the actor, the role, the level, the reason and the timestamp; the audit log rejects `UPDATE` and `DELETE` at the database; a registered contract stores its hash and recomputes it on read. "Who approved the replacement" is a query, not a memory.
3. **The system records what happened, it does not pretend to do what it cannot.** A contract is registered, not signed. A publication is rendered and recorded, not pushed through a job-board API. A candidate never gets an account. Each of those boundaries is an ADR with the alternative that was rejected.

**Why it is built this way:** the product is sold as a perpetual licence and installed on the client's server, or hosted by us. That makes offline operation, one binary and tenant isolation architectural constraints rather than features. One part-time author cannot operate a distributed system, so it is a modular monolith with a database-level tenancy guarantee.

## The flow

```mermaid
flowchart LR
    Request["Solicitud<br/>nueva, reemplazo, temporal,<br/>extensión o baja"] --> Approval["Aprobación<br/>cadena multinivel"]
    Approval --> Vacancy["Vacante<br/>plantilla congelada"]
    Vacancy --> Publication["Publicación<br/>texto + registro"]
    Publication --> Intake["CVs<br/>buzón dedicado"]
    Intake --> Questionnaire["Cuestionario<br/>árbol dependiente"]
    Questionnaire --> Screening["Filtro<br/>knockout / bandera"]
    Screening --> Interviews["Entrevistas<br/>etapas y panel"]
    Interviews --> Finalist["Finalista<br/>propuesto, confirmado,<br/>validado"]
    Finalist --> Offer["Oferta<br/>banda salarial"]
    Offer --> Contract["Contrato<br/>firma, hash y ciclo"]
    Contract --> Employee["Empleado<br/>y colocación"]

    Questionnaire -. knockout .-> Rejected["Postulación rechazada"]
    Screening -. rechazo .-> Rejected
    Interviews -. rechazo por etapa .-> Rejected
    Finalist -. rechazo con motivo .-> Interviews
    Offer -. declina o vence .-> Rejected

    Contract -. temporal .-> Expiry["Cierre automático<br/>al vencer"]
    Contract -. envío de agencia .-> Placement["Colocación<br/>y honorario"]
```

## Stack

.NET 10 · ASP.NET Core · PostgreSQL 18 · EF Core · React 19 + Vite + TypeScript · IBM Plex · xUnit + Testcontainers + Playwright · one self-contained binary, no Docker on the client's host. The community site is a separate React 19 + Vite project; the demo tenant shares the same stack and is refreshed by a small container job.

## Scope

| Concept | Value |
| :--- | :--- |
| Functional requirements | 148 across 18 modules |
| Non-functional targets | 42 in 8 groups |
| Releases | `0.0.1` through `2.2.0`; the V2 parity cycle adds 136 tasks |
| Data model | 80 tables, every one with a row-level security policy |
| API contract | 240 operations, specified before implementation |
| Decision records | 9 |
| Backend suite | 596 cases: 507 integration, 87 unit, 2 contract |
| Browser suite | 56 cases in Chromium, Chrome, Firefox and WebKit |
| Community site | `landing/`, React 19 + TypeScript + Vite, bilingual, static, no CMS |
| Demo | dedicated `demo` tenant, curated seed, daily container refresh |
| `0.0.1`–`1.2.0` baseline | 145 tasks · 836 h |
| Original build estimate | 756 h, about 893 with integration |

## Status

Implementation through `2.2.0`. The first three waves (`0.0.1` through `0.2.2`), the interviews slice (`0.3.1`), the offer-and-contract slice (`0.3.2`), the closing patch (`0.3.3`), the record slice (`0.4.1`), the product slice (`0.5.1`), the hosted service (`1.0.0`), its operational closure (`1.1.0`) and the hardening release (`1.2.0`) are complete. The V2 parity cycle is complete through `2.2.0`: foundation and agency in one product, portal and health, requests, interviews and finalist, contract and cycle, notifications, times and reports, agency, and the four-engine polish. All 148 requirement IDs are traced. `1.2.0` leaves one annotated pending: the elevated Windows service registration (the 1.1.0 rollback rehearsal is done). The scope is in [`docs/V2.md`](docs/V2.md) and its delivery plan in [`docs/V2-TASKS.md`](docs/V2-TASKS.md).

## Beyond the corporate core

- **Agency mode.** Client organizations, memberships, submissions, placements and fees; client reports and an XLSX export. The same tenant serves a company and an agency without crossing their rows.
- **Bilingual interface.** A selector in the topbar and on the sign-in sheet stores the choice in the browser and renders the whole surface in Spanish or English, with `es-MX` / `en-US` dates and amounts. The browser suite proves the switch.
- **Community site.** [`landing/README.md`](landing/README.md) is a standalone React 19 + Vite project: bilingual in place, self-hosted IBM Plex, the direction C mark, a 1200×630 social card in both languages, and real product captures. It is a static page with no backend that explains the project and links to the repository, documentation and issues.
- **Demo.** [`docs/DEMO.md`](docs/DEMO.md) describes a dedicated `demo` tenant with a curated dataset (pending approval, open vacancy, candidates across stages, interviews, a client and two placements) and a daily container refresh. The runtime uses `cantera_app`, a `NOSUPERUSER NOBYPASSRLS` role, so row-level security is actually enforced.
- **Performance harness.** [`docs/PERF.md`](docs/PERF.md) describes a separate `perf` tenant with 50,000 candidates, 500 positions, 10,000 writable applications and 50 sessions, four k6 profiles with the NFR thresholds, a Playwright org-chart render measurement and a Lighthouse pass. It runs as `cantera_app`, so RLS is part of the number. The first pass found two quadratic reports (84 s and 92 s) and a request list with one round trip per pending request (10.8 s p95); the reports are now 1.16 s and 0.82 s, the list 241 ms, and every NFR profile is green on the development machine. The same harness runs on Windows + WSL with the distro capped at 4 vCPU / 8 GB, the API published and the load generator on Windows. The 2026-12-14 WSL pass measured reads p95 107 ms, writes 72 ms, pipeline 37 ms, reports at most 1.11 s, org chart at most 138 ms and FCP 0.65 s. A 100-VU capacity benchmark has its own bar (p95 ≤ 600 ms, 0 failures, ≥ 250 req/s); two runs measured 255–262 req/s and p95 553–593 ms.

Open items: the e-signature provider if a client requires one, the uptime target for hosted mode, and the production domain for the landing. See [`docs/ACLARACIONES.md`](docs/ACLARACIONES.md).

## Where to start

| Reader | Entry point |
| :--- | :--- |
| Someone evaluating the design | This page, then [`docs/REQUIREMENTS.md`](docs/REQUIREMENTS.md) and [`docs/adr/`](docs/adr/README.md) |
| A developer starting the build | [`ONBOARDING.md`](ONBOARDING.md), then [`docs/TASKS.md`](docs/TASKS.md) and [`docs/SCAFFOLD.md`](docs/SCAFFOLD.md) |
| An AI agent working on the code | [`docs/agent-docs/CONTEXT.md`](docs/agent-docs/CONTEXT.md) |
| Someone operating an installation | [`docs/OPERATIONS.md`](docs/OPERATIONS.md) |
| Someone preparing a demo | [`docs/DEMO.md`](docs/DEMO.md), the dedicated tenant and its daily refresh |
| Someone measuring performance | [`docs/PERF.md`](docs/PERF.md), the seed, the k6 profiles and the baseline |
| Someone promoting the product | [`landing/README.md`](landing/README.md), the standalone community site |
| Someone auditing the reasoning | [`docs/ACLARACIONES.md`](docs/ACLARACIONES.md), which records what was rejected and why |

## Documentation set

| Document | Answers |
| :--- | :--- |
| [`REQUIREMENTS.md`](docs/REQUIREMENTS.md) | What it must do, with an ID and a verifiable criterion |
| [`NFR.md`](docs/NFR.md) | How fast, secure and recoverable, with numbers and a method |
| [`ARCHITECTURE.md`](docs/ARCHITECTURE.md) | Modules, boundaries, state machines |
| [`SCHEMA.md`](docs/SCHEMA.md) | Tables, DDL, indexes and the query each one answers |
| [`API.md`](docs/API.md) + [`api/openapi.yaml`](docs/api/openapi.yaml) | The contract, before the code |
| [`UI.md`](docs/UI.md) | Every screen and its empty, error and edge states |
| [`DESIGN-SYSTEM.md`](docs/DESIGN-SYSTEM.md) | Tokens, motion, prohibitions, voice |
| [`SECURITY.md`](docs/SECURITY.md) | Threats, controls and the declared gaps |
| [`ANALISIS-SEGURIDAD.md`](docs/ANALISIS-SEGURIDAD.md) | Security and risk review of 2026-12-14: findings, evidence, prioritized fixes and answers |
| [`FLOWS.md`](docs/FLOWS.md) | The flows that carry correctness, with their failure paths |
| [`SPEC.md`](docs/SPEC.md) | Business rules, validations, error scenarios, testing |
| [`TRACEABILITY.md`](docs/TRACEABILITY.md) | Requirement to endpoint to table to test, both directions |
| [`TASKS.md`](docs/TASKS.md) | The next release in tasks of at most 8 hours |
| [`V2.md`](docs/V2.md) + [`V2-TASKS.md`](docs/V2-TASKS.md) | The parity cycle: scope, releases and delivery plan |
| [`RIESGOS.md`](docs/RIESGOS.md) | What can go wrong, its early signal and its mitigation |
| [`OPERATIONS.md`](docs/OPERATIONS.md) | Install, update, backup, restore, incidents |
| [`DEMO.md`](docs/DEMO.md) | The demo tenant, its curated seed and its daily refresh |
| [`PERF.md`](docs/PERF.md) | The performance tenant, the k6 profiles, the baseline and its open findings |
| [`ROADMAP.md`](docs/ROADMAP.md) | Releases, their definition of done and the demo each one enables |
| [`GLOSSARY.md`](docs/GLOSSARY.md) | The vocabulary and the terms deliberately avoided |
| [`landing/README.md`](landing/README.md) | The community site, its brand and its project links |
| [`CHANGELOG.md`](CHANGELOG.md) | The release history |

## Verification

```bash
# Docs: completeness, traceability, cross-consistency and task arithmetic
python .agents/skills/docs-pipeline/scripts/run-all.py .

# Anti-slop: the prohibitions in DESIGN-SYSTEM.md section 11
python scripts/check-slop.py .

# Backend: 533 cases (447 integration, 84 unit, 2 contract)
dotnet test tests/Cantera.UnitTests/Cantera.UnitTests.csproj
dotnet test tests/Cantera.ContractTests/Cantera.ContractTests.csproj
powershell -ExecutionPolicy Bypass -File .\scripts\test-integration.ps1
# The same run with the coverage ratchet (Application 81.0 %, Domain 80.0 %)
powershell -ExecutionPolicy Bypass -File .\scripts\test-integration.ps1 -Coverage

# Browser: 56 cases in each engine
powershell -ExecutionPolicy Bypass -File .\scripts\e2e.ps1
powershell -ExecutionPolicy Bypass -File .\scripts\e2e.ps1 -Project chrome
powershell -ExecutionPolicy Bypass -File .\scripts\e2e.ps1 -Project firefox
powershell -ExecutionPolicy Bypass -File .\scripts\e2e.ps1 -Project webkit

# Landing
cd landing; npm run build

# Demo: reset and reseed the demo tenant
.\scripts\demo\refresh.ps1
```

The four docs gates must pass; a set that passes them is complete and internally consistent, which is the floor, not the verdict.
