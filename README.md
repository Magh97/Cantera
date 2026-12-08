# Cantera

A recruitment system for a company that hires through an approval, not through an inbox. It covers the process from a request for a new position or a replacement of someone who left, to the vacancy being filled: catalogs, publication, CV intake, an intake questionnaire with dependent questions, screening, interviews, the offer and the registered contract.

**Working name.** Cantera is the name used through this documentation. It is verified against trademark and domain availability before v0.1; the decision is recorded in [`docs/ACLARACIONES.md`](docs/ACLARACIONES.md) (P32).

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

.NET 10 · ASP.NET Core · PostgreSQL 18 · EF Core · React 19 + Vite + TypeScript · IBM Plex · xUnit + Testcontainers + Playwright · one self-contained binary, no Docker on the client's host.

## Scope

| Concept | Value |
| :--- | :--- |
| Functional requirements | 148 across 18 modules |
| Non-functional targets | 42 in 8 groups |
| Releases | 7 themes, 11 slices |
| Data model | 79 tables, every one with a row-level security policy |
| API contract | 234 operations, specified before implementation |
| Decision records | 9 |
| Three waves, interviews, closing, the record, the product, the hosted service and its hardening, task-ready | 145 tasks · 836 h · `0.0.1` to `1.2.0` |
| Build estimate | 756 h, about 893 with integration |

## Status

Implementation through `2.2.0`. The first three waves (`0.0.1` through `0.2.2`), the interviews slice (`0.3.1`), the offer-and-contract slice (`0.3.2`), the closing patch (`0.3.3`), the record slice (`0.4.1`), the product slice (`0.5.1`), the hosted service (`1.0.0`), its operational closure (`1.1.0`) and the hardening release (`1.2.0`) are complete. The V2 parity cycle is complete through `2.2.0`: foundation and agency in one product, portal and health, requests, interviews and finalist, contract and cycle, notifications, times and reports, agency, and the four-engine polish. All 148 requirement IDs are traced. `1.2.0` leaves two annotated pendings: the coverage threshold and the rollback/Windows service rehearsal. The scope is in [`docs/V2.md`](docs/V2.md) and its delivery plan in [`docs/V2-TASKS.md`](docs/V2-TASKS.md).

Open with a date: the product name (P32), the e-signature provider if a client requires one, and the uptime target for hosted mode. See [`docs/ACLARACIONES.md`](docs/ACLARACIONES.md).

## Where to start

| Reader | Entry point |
| :--- | :--- |
| Someone evaluating the design | This page, then [`docs/REQUIREMENTS.md`](docs/REQUIREMENTS.md) and [`docs/adr/`](docs/adr/README.md) |
| A developer starting the build | [`ONBOARDING.md`](ONBOARDING.md), then [`docs/TASKS.md`](docs/TASKS.md) and [`docs/SCAFFOLD.md`](docs/SCAFFOLD.md) |
| An AI agent working on the code | [`docs/agent-docs/CONTEXT.md`](docs/agent-docs/CONTEXT.md) |
| Someone operating an installation | [`docs/OPERATIONS.md`](docs/OPERATIONS.md) |
| Someone preparing a demo | [`docs/DEMO.md`](docs/DEMO.md), the dedicated tenant and its daily refresh |
| Someone promoting the product | [`landing/README.md`](landing/README.md), the standalone marketing site |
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
| [`FLOWS.md`](docs/FLOWS.md) | The flows that carry correctness, with their failure paths |
| [`SPEC.md`](docs/SPEC.md) | Business rules, validations, error scenarios, testing |
| [`TRACEABILITY.md`](docs/TRACEABILITY.md) | Requirement to endpoint to table to test, both directions |
| [`TASKS.md`](docs/TASKS.md) | The next release in tasks of at most 8 hours |
| [`RIESGOS.md`](docs/RIESGOS.md) | What can go wrong, its early signal and its mitigation |
| [`OPERATIONS.md`](docs/OPERATIONS.md) | Install, update, backup, restore, incidents |
| [`ROADMAP.md`](docs/ROADMAP.md) | Releases, their definition of done and the demo each one enables |
| [`GLOSSARY.md`](docs/GLOSSARY.md) | The vocabulary and the terms deliberately avoided |

## Verification

```bash
python .agents/skills/docs-pipeline/scripts/run-all.py .
```

Four gates: completeness, traceability, cross-consistency and task arithmetic. A set that passes them is complete and internally consistent, which is the floor, not the verdict.
