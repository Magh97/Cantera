# Technical specification

Business rules as condition and action, the validations each one implies, the error scenarios that must be designed rather than discovered, and how each layer is tested.

**Related:** [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`API.md`](API.md) · [`SCHEMA.md`](SCHEMA.md) · [`FLOWS.md`](FLOWS.md) · [`SECURITY.md`](SECURITY.md)

---

## 1. Business rules

Business rules use their own namespace (`RN`) so they are never mistaken for requirements.

### 1.1 Tenancy and identity

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-01 | A request is authenticated | The tenant comes from the session; a tenant identifier in the body or query is ignored and logged |
| RN-02 | A transaction opens | `app.tenant_id` is set with `set local`; no transaction runs without it, including the worker |
| RN-03 | A user is deactivated | New sign-ins fail immediately; records authored by the user keep the author and a deactivated marker |
| RN-04 | A user holds no role | Every non-public operation returns `FORBIDDEN`; the account is valid but useless |
| RN-05 | A refresh token is replayed | The whole family is revoked and the attempt is audited |
| RN-06 | A password reset is issued | Every session of that user is revoked and the temporary credential must change on first use |

### 1.2 Organization and roster

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-07 | A position's parent is set to itself or a descendant | Reject with `ORG_CYCLE`; nothing changes |
| RN-08 | A position is single-headcount and already has an active holder | Reject the assignment with `POSITION_OCCUPIED` |
| RN-09 | An employee is terminated | Status becomes `terminated`, the position is freed, the termination is audited, and the record cannot be edited except for the reason |
| RN-10 | A termination date is in the future | Reject with `TERMINATION_INVALID`; a future exit is a planned exit and is not supported in v1.0 |
| RN-11 | A Solicitante creates a request on behalf of an employee | The employee's reporting chain must contain the requester; otherwise `NOT_IN_REPORTING_CHAIN` |
| RN-12 | A replacement request is created | It must reference a terminated employee whose position is the requested position; the exit date is copied, not typed |
| RN-13 | A position has no active holder and no parent holder | The level-1 approver falls back to the tenant's configured approver, and the fallback is shown in the request |
| RN-61 | The org chart is requested without a unit | Returns the root unit and every descendant; above 500 positions it returns `CHART_TOO_LARGE` with the count so the client narrows the scope, never a silently truncated tree |
| RN-62 | A position's holder is terminated | The position shows as vacant, the reporting line resolves to the parent position's holder, and the terminated person appears only when `includeTerminated` is true |
| RN-63 | The graph is opened | Only the company node is rendered; each click on a collapsed node adds its immediate children and stops there, so one click never reveals grandchildren. The payload is one scoped tree, so expansion is a render decision and not a new request |
| RN-64 | A node has hidden descendants | The node shows the count, and the count equals the number of nodes in its subtree that are not currently rendered |
| RN-65 | The expanded set changes | Expansion and selection are view state: they survive a mode switch, are not persisted to the server, and a reload starts from the company node again |

### 1.3 Requisition and approval

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-14 | A request is submitted | `budget_monthly > 0`, `justification` has at least 40 characters and the template is active; otherwise `REQUEST_INCOMPLETE` |
| RN-15 | A request is submitted | Fields freeze; the only way to edit is to return it to draft, which preserves the approval history of the previous round |
| RN-16 | Level 2 decides before level 1 | Reject with `APPROVAL_OUT_OF_ORDER` |
| RN-17 | A decision is recorded | The actor must be the resolved approver for that level, not merely hold the Aprobador role |
| RN-18 | A rejection is recorded | Reason of at least 10 characters; the request moves to `rejected` and a resubmission starts round + 1 |
| RN-19 | An approved request is converted | Exactly one vacancy is created; a second conversion returns `REQUEST_ALREADY_CONVERTED` |
| RN-20 | An approved request has a vacancy | Cancelling the request is refused; the vacancy must be closed first |
| RN-21 | The vacancy closes at zero openings | The request moves to `filled` in the same transaction |

### 1.4 Vacancy and publication

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-22 | A vacancy is created | The job template must be active; otherwise `VACANCY_TEMPLATE_REQUIRED` |
| RN-23 | A vacancy is created | The template version and a full snapshot are copied into the vacancy; later template edits do not touch it |
| RN-24 | A publication is recorded as `published` | A URL is required; `PUBLICATION_TOO_LONG` if the rendered text exceeds the channel limit |
| RN-25 | A template placeholder has no value | `TEMPLATE_PLACEHOLDER_UNKNOWN`, listing the placeholder; no partial render is stored |
| RN-26 | A vacancy is paused | New intakes route to the queue as `unrouted`; the pipeline stays readable |
| RN-27 | A vacancy is closed | Every active application is either hired, rejected or withdrawn; a closing with active applications returns `VACANCY_STATE_INVALID` listing them |
| RN-28 | A vacancy is abandoned | A reason of at least 10 characters is required and the parent request returns to `approved` |

### 1.5 Intake and candidate

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-29 | A file arrives by mail or upload | Type is sniffed from content, not extension; executables, macros and encrypted archives are rejected with `FILE_REJECTED` |
| RN-30 | A file exceeds 15 MB or the tenant quota | Reject; nothing is written to storage |
| RN-31 | The same content hash already exists in the tenant | Reuse the stored file, create a new intake marked `duplicate`, and do not store a second copy |
| RN-32 | An intake is routed | A candidate is created or attached; the privacy notice version and timestamp are recorded; otherwise `CONSENT_REQUIRED` |
| RN-33 | A candidate email already exists and is not anonymized | The API refuses a second candidate and offers merge; an explicit `force` is not provided |
| RN-34 | Two candidates are merged | Applications, documents and events move to the survivor; the absorbed record is marked and hidden from search |
| RN-35 | An erasure is requested | Refuse with `CANDIDATE_HAS_ACTIVE_APPLICATION` while any application is active; otherwise anonymize, delete files, keep the application with an anonymous actor |
| RN-36 | The retention sweep runs | Candidates with `last_activity_at` older than the tenant retention and no active application are anonymized; the count is reported |
| RN-37 | A notification targets a blocked candidate | The send is skipped and logged as `skipped`, never as `failed` |

### 1.6 Questionnaire and screening

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-38 | A question has a condition | The condition must reference a question earlier in the same questionnaire; a forward or self reference returns `QUESTION_CONDITION_INVALID` |
| RN-39 | A dependent question's condition is false | The question is hidden, not shown disabled, and any stored answer is discarded on re-evaluation |
| RN-40 | A required question is unanswered | Advancing from screening returns `QUESTION_ANSWER_REQUIRED` with the question code |
| RN-41 | A knockout answer fails | Screening result is `failed` regardless of the remaining answers; the decision can still be overridden by an Aprobador with a reason |
| RN-42 | A red-flag answer is present | The result is unchanged and the application is flagged; the flag is visible in the pipeline and cannot be cleared without a note |
| RN-43 | A questionnaire with answers is edited | A new version is created; existing applications keep the version they answered |
| RN-44 | The same questionnaire is attached twice to a vacancy | The second attach replaces the version, and the pipeline shows which version each application answered |

### 1.7 Pipeline, interviews, offer, contract

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-45 | A stage move is not in the transition table | `STAGE_TRANSITION_INVALID`, listing the allowed destinations |
| RN-46 | A rejection is recorded | A reason code from the seeded list is mandatory; the rejection writes a transition and a candidate event |
| RN-47 | A stage SLA is exceeded | The application is flagged; the flag is computed on read from `current_since` and business days, not stored |
| RN-48 | An interview overlaps another for any panel member | `INTERVIEW_CONFLICT`, listing the conflicting interview and its owner |
| RN-49 | Feedback is resubmitted | Version + 1; the previous version is kept and the weighted score is recomputed from the latest version only |
| RN-50 | An offer salary is outside the template band | `OFFER_OUT_OF_BAND`; an override requires the Aprobador role and a reason of at least 20 characters, and the reason is audited |
| RN-51 | An offer is extended | The expiry is the tenant's business days from today; a date in the past is rejected |
| RN-52 | An offer is accepted after its expiry | `OFFER_EXPIRED`; the application does not move |
| RN-53 | A contract is registered | Every required document type of the vacancy template has at least one version; otherwise `HIRING_DOCUMENTS_MISSING` with the full list |
| RN-54 | A contract is registered | `start_date >= signature_date`; the file hash is computed and stored with the record |
| RN-55 | A contract is read | The hash is recomputed; a mismatch returns `CONTRACT_TAMPERED` and the read still returns the record with a warning flag |
| RN-56 | A contract is registered | The application moves to `contratado`, the vacancy's openings decrease by one, and at zero the vacancy closes and the request is filled — one transaction |

### 1.8 Operations

| Rule | Condition | Action |
| :--- | :--- | :--- |
| RN-57 | The binary starts against a database with a newer migration | Refuse to start with `SCHEMA_AHEAD`; never run a downgrade |
| RN-58 | The license is expired or its signature does not verify | Sign-in returns `LICENSE_INVALID`; reads that do not require a session keep working so data can be exported |
| RN-59 | The SMTP send fails | The business transaction commits, the log row is `failed`, and the worker retries up to three times |
| RN-60 | The worker starts a job while another instance holds it | The advisory lock makes the second instance skip the job silently |

---

## 2. Validations

| Field | Rule | On violation |
| :--- | :--- | :--- |
| `justification` | ≥ 40 characters, ≤ 2,000 | `REQUEST_INCOMPLETE` |
| `budget_monthly` | > 0, ≤ 12 × the template maximum | `VALIDATION_FAILED` |
| `headcount` | 1 – 50 | `VALIDATION_FAILED` |
| `salary_min`, `salary_max` | min ≤ max, both > 0 | `SALARY_BAND_INVALID` |
| `offer.salary_monthly` | Within band or audited override | `OFFER_OUT_OF_BAND` |
| `employee_number` | Unique per tenant, 1–20 characters | `EMPLOYEE_NUMBER_TAKEN` |
| `termination_date` | Not in the future, not before `hire_date` | `TERMINATION_INVALID` |
| `question.code` | Unique per questionnaire, `[a-z0-9_]{2,40}` | `VALIDATION_FAILED` |
| `question.order_no` | Unique per questionnaire, 1–200 | `VALIDATION_FAILED` |
| `interview.scheduled_at` | In the future at creation | `VALIDATION_FAILED` |
| `contract.start_date` | ≥ `signature_date` | `VALIDATION_FAILED` |
| `file` | ≤ 15 MB, declared type in the allow list, content matches | `FILE_REJECTED` |
| Email | RFC-shaped, lowercased before storage | `VALIDATION_FAILED` |
| Phone | Digits, spaces, `+`, `-`; 7–20 characters | `VALIDATION_FAILED` |

Two validations deserve their own note. The **email** is lowercased on write and compared on the lowercase form, because two accounts differing only in case are one account. The **file type** is decided by content sniffing plus an extension allow list that must agree; a `.pdf` that is not a PDF is rejected even though its name says otherwise.

---

## 3. Error scenarios

| Scenario | What the user sees | What the system does |
| :--- | :--- | :--- |
| Two approvers decide at once | The second receives `CONFLICT` with the current state | Optimistic concurrency on `headcount_request.version`; the first decision wins |
| A vacancy closes while an application is mid-interview | `VACANCY_STATE_INVALID` listing the active application | No partial close; the recruiter must resolve the application first |
| A contract is registered twice | The second returns `CONFLICT` | Unique constraint on `contract.application_id` |
| The mailbox returns 50 identical messages | One intake, 49 marked `duplicate` | Deduplication by message ID, then by content hash |
| A candidate answers a conditional question whose parent is later corrected | The dependent answer is discarded | Re-evaluation discards answers whose condition no longer holds |
| An offer letter is requested before the offer is extended | `VALIDATION_FAILED` | The letter is generated only from an extended, accepted or declined offer |
| The template band changes after an offer | The offer keeps its band snapshot | The offer stores the band it was validated against |
| The database is unreachable during a health probe | 503 within five seconds | Readiness fails fast; liveness stays 200 |
| A restore is needed during business hours | Documented in the runbook | The procedure names the dump, the command and the expected 8-hour window |

---

## 4. Testing strategy

| Layer | Tool | What it proves |
| :--- | :--- | :--- |
| Unit — domain | xUnit | Every state machine transition, including every illegal one; the questionnaire condition evaluator with nested conditions |
| Unit — validation | xUnit + a validator per request | Each rule in section 2 has one failing case and one passing case |
| Integration — data | Testcontainers PostgreSQL | Migrations apply from zero, RLS isolates two tenants, the audit trigger rejects UPDATE, unique constraints hold |
| Integration — adapters | WireMock for SMTP and S3 | A send failure does not roll back; a storage failure leaves no orphan row |
| Contract | Generated tests from `openapi.yaml` | Every operation answers the declared status codes; every error code in [`API.md`](API.md) is reachable |
| End to end | Playwright | The five flows of [`FLOWS.md`](FLOWS.md), happy path and the named failure path |
| Accessibility | axe-core in the E2E run | Zero serious or critical findings per screen (NFR-7.1) |
| Architecture | Reflection tests | No module reaches another module's entities; no endpoint lacks a role declaration |

Coverage is reported per area, not as one number: the gate is 80% on the critical path (approval, stage transition, contract registration, isolation) and no gate elsewhere. A global percentage hides the one module nobody tested.

**Test data.** Every integration test seeds two tenants, one job template with documents, one general questionnaire with a dependent question, and one employee with a manager. Fixtures are built by a builder, not by SQL strings, so a schema change breaks one file instead of forty.
