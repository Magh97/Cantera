# Roadmap

Seven themes, eleven delivery slices, from the walking skeleton to a hosted multi-tenant service. Every release is deployed and recorded before the next one starts.

> **Scope rule.** The first client constrains v0.1; the generic product arrives with two installations running. Releases are build order, not scope cuts (P34, [`ACLARACIONES.md`](ACLARACIONES.md)).

**Related:** [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`TASKS.md`](TASKS.md) · [`OPERATIONS.md`](OPERATIONS.md) · [`SCAFFOLD.md`](SCAFFOLD.md)

---

## The rule that governs everything

> **A release is finished when the five criteria are met. The next release does not start until then.**

| # | Definition of done | Verification |
| :--- | :--- | :--- |
| 1 | Installed on a host that is not the development machine, reachable over HTTPS | Open it from a second machine on the network |
| 2 | A real user completes the release's main flow without notes | Walk the flow and write what surprised them |
| 3 | The release's tests pass in CI | `dotnet test` and `npm run test:e2e` green |
| 4 | Seed data a recruiter would recognise, not "Puesto 1" | A believable tenant with real-looking positions |
| 5 | The four documentation checks pass | `run-all.py` green |

## Release overview

| Release | Theme | Versions | Requirements | Hours | Demo value |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **v0.0** | Baseline: walking skeleton | `0.0.1` | 10 | 54 h | Sign in on the LAN, two tenants isolated |
| **v0.1** | The request | `0.1.1` → `0.1.3` | 48 | 218 h | A replacement request becomes a published vacancy |
| **v0.2** | The candidates | `0.2.1` → `0.2.2` | 31 | 145 h | A CV arrives, answers a questionnaire, moves through the pipeline |
| **v0.3** | The decision | `0.3.1` → `0.3.3` | 31 | 140 h | Interviews, offer, signed contract, vacancy closed, the record reopened |
| **v0.4** | The record | `0.4.1` | 26 | 109 h | Notifications, reports and the audit trail |
| **v0.5** | The product | `0.5.1` | 6 | 50 h | One binary, one service, offline licence, tested rollback |
| **v1.0** | The service | `1.0.0` | 2 | 40 h | A hosted tenant provisioned in minutes |

**Totals:** 146 requirements · 11 slices · 756 h of plan. With 18% integration and rework, about 893 h. At 12 h per week that is 70 weeks; at 20 h, 42 weeks. The ranges in this table are the plan's hours, not guesses: the task plan measures v0.0 and v0.1 and the later themes are estimated from the same module sizes.

### Delivery versions

| Release | Version | Theme | Requirements | Criterion of done |
| :--- | :--- | :--- | :--- | :--- |
| v0.0 | **0.0.1** | Walking skeleton | 10 | Login, tenant isolation proved with two tenants, health probes, a restored backup |
| v0.1 | **0.1.1** | Organization, roster and catalogs | 26 | A tenant's units, positions, employees and three catalogs exist, the roster is imported from CSV, and the org chart reads in table, tree and graph, expanding one level per click |
| v0.1 | **0.1.2** | Request and approval | 13 | A replacement for a terminated employee is requested, approved at two levels, and the trail is immutable |
| v0.1 | **0.1.3** | Vacancy and publication | 9 | The approved request becomes a vacancy with a frozen template and three rendered publication texts |
| v0.2 | **0.2.1** | Intake and candidate | 15 | A CV from the mailbox becomes a candidate with consent and an application |
| v0.2 | **0.2.2** | Questionnaire and pipeline | 16 | A dependent question hides and shows correctly; a knockout rejects; the pipeline moves |
| v0.3 | **0.3.1** | Interviews and finalists | 7 | Three interviewers score; the weighted result ranks two finalists |
| v0.3 | **0.3.2** | Offer and contract | 13 | An out-of-band offer is overridden with a reason; the contract registers and the vacancy closes |
| v0.4 | **0.4.1** | Notifications, reports and retention | 26 | Five events send mail; seven reports answer; a 24-month candidate is anonymized |
| v0.5 | **0.5.1** | Installer, update and licence | 6 | Install on a clean host in under an hour, update, roll back, activate offline |
| v1.0 | **1.0.0** | Hosted multi-tenant | 2 | Provision a tenant, sign in on its host, prove isolation against another tenant |

---

## v0.0 — Baseline

**Goal: prove the pipeline before writing domain logic.** Login, tenancy, health, backup and restore. No recruitment module yet.

| Version | Criterion |
| :--- | :--- |
| **0.0.1** | Two tenants exist in one database; a session bound to A reads zero rows of B; a nightly dump restores into a clean database in under 8 hours |

## v0.1 — The request

**Goal: the path the user asked for first.** From "someone left" to "the vacancy is published".

| Version | What it adds | Why this cut |
| :--- | :--- | :--- |
| **0.1.1** | Organization, positions, roster, job templates, publication channels and templates, document types, audit, org chart | Nothing downstream can be entered without a catalog to choose from, and the chart is how the client verifies the structure is real |
| **0.1.2** | Headcount request, approval chain, termination recording, replacement linkage | The approval is the control the client is buying |
| **0.1.3** | Vacancy creation with a frozen snapshot, channel selection, rendered publication text | The end of the flow is a text a recruiter can paste into LinkedIn today |

**Closure of v0.1, in two halves.** A real replacement runs end to end in under 20 minutes of active work, with the rendered texts pasted into three channels, **and** a second case fails as designed: a request approved at level 2 before level 1 is refused with `APPROVAL_OUT_OF_ORDER` and the refusal is written in the closure log. A release that only shows what worked is marketing.

## v0.2 — The candidates

**Goal: the CV stops living in an inbox.**

| Version | What it adds | Why this cut |
| :--- | :--- | :--- |
| **0.2.1** | Mailbox ingestion, upload, deduplication, candidate, consent, merge | The intake queue is the daily screen; without it the rest has no input |
| **0.2.2** | General and job questionnaires with dependent questions, screening, pipeline, rejection reasons | The questionnaire is where the job-specific knowledge enters the process |

The job-specific questionnaire is the reason this release exists: a Driver vacancy asks for a licence and a Developer vacancy asks for certifications, from the same engine.

## v0.3 — The decision

**Goal: a hire, with evidence.**

| Version | What it adds | Why this cut |
| :--- | :--- | :--- |
| **0.3.1** | Interview scheduling, panel conflicts, structured feedback, weighted score, finalist comparison | The score is the argument the hiring manager takes to direction |
| **0.3.2** | Offer with band validation and override, expiry, response, document checklist, contract registration, vacancy closure | The closing transaction is the product's promise: the vacancy is filled |
| **0.3.3** | Contract read and screen reload, offer read by id, persistent storage, browser coverage for intake, pipeline, interviews and the reopened contract | A closed record must reopen; the browser suite should prove the flows it ships |

## v0.4 — The record

**Goal: the system tells people what happened, and answers what happened.**

| Item | Detail |
| :--- | :--- |
| Notifications | Five events, SMTP per tenant, retry, delivery log |
| Reports | Funnel, time to fill, cost per hire, sources, SLA, rejections, terminations |
| Retention and erasure | Sweep, anonymisation, export |
| Audit viewer | Query and diff |

## v0.5 — The product

**Goal: sell it without being there.**

| Item | Detail |
| :--- | :--- |
| Install | Self-contained binary, service registration, documented 60-minute install |
| Update | Versioned package, automatic migrations, `SCHEMA_AHEAD` guard |
| Rollback | Tested, with the data-loss window stated before the update |
| Licence | Offline signed file, no phone-home |

## v1.0 — The service

**Goal: host it for a client who does not want a server.**

| Item | Detail |
| :--- | :--- |
| Provisioning | Tenant, seed catalogs, first administrator, storage prefix |
| Hosted mode | Per-tenant host, shared database with RLS, connection pooling |
| Closure | Two tenants on one deployment, isolation proved, one tenant exported and deleted |

A v1.0 that only adds two requirements is not a small release: those two requirements are the shape of a business model, and every operational assumption changes with them.

## V2 — Functional parity

The next cycle closes the functional gap with the client's production recruiting system: corporate and agency modes, organization as a business entity, candidate portal, health questionnaire, department leads, recruiter assignment, in-app notifications, finalist validation and process timing. It is specified in [`V2.md`](V2.md) and is not decomposed yet.

---

## Risks that move this roadmap

| Risk | Effect | Mitigation |
| :--- | :--- | :--- |
| The first client demands onboarding and payroll | v1.0 slips indefinitely | The boundary is written in [`REQUIREMENTS.md`](REQUIREMENTS.md) and in the contract |
| A client requires e-signature | v0.3 grows by a product | The port exists; the integration is a separate ADR and a separate price |
| The mailbox is the client's Exchange with OAuth | v0.2.1 grows | IMAP with an app password is the v0.2 scope; OAuth is a conditional v0.2 add |
| v0.1 exceeds 195 h | The business model does not close | The task plan is re-estimated at 0.1.3 closure and the roadmap is corrected, not the points |
