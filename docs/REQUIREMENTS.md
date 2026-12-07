# Requirements

Every functional requirement with a stable ID, a priority, the release that delivers it, and a verifiable acceptance criterion.

**This is the spine.** Every other document references these IDs: [`ARCHITECTURE.md`](ARCHITECTURE.md) for module boundaries, [`API.md`](API.md) for endpoints, [`SCHEMA.md`](SCHEMA.md) for data, [`UI.md`](UI.md) for screens, [`SPEC.md`](SPEC.md) for business rules, and [`TRACEABILITY.md`](TRACEABILITY.md) for the cross-check.

**Related:** [`NFR.md`](NFR.md) · [`TASKS.md`](TASKS.md) · [`TRACEABILITY.md`](TRACEABILITY.md) · [`ROADMAP.md`](ROADMAP.md)

---

## How to read this document

| Field | Values |
| :--- | :--- |
| **ID** | `MODULE-NN`. Stable: never reused, never renumbered, even if the requirement is dropped |
| **Priority** | `Must` — without it there is no product. `Should` — important, not critical. `Could` — nice to have |
| **Release** | The `0.x.y` slice that delivers it. Exactly one slice per requirement |
| **Acceptance criterion** | A statement a person or a test can decide to be true or false |

**Totals:** 143 requirements across 17 modules. 110 Must · 25 Should · 8 Could.

| Module | Name | Requirements | Must | Release range |
| :--- | :--- | :--- | :--- | :--- |
| `TEN` | Tenant, settings and license | 7 | 6 | 0.0.1 → 1.0.0 |
| `IAM` | Users, roles and session | 9 | 7 | 0.0.1 → 1.0.0 |
| `AUD` | Audit trail | 4 | 2 | 0.1.1 → 0.4.1 |
| `ORG` | Organization, positions, staff roster and org chart | 16 | 12 | 0.1.1 → 0.4.1 |
| `TPL` | Catalogs: job, publication and documents | 12 | 11 | 0.1.1 → 0.4.1 |
| `REQ` | Headcount request and approval | 9 | 8 | 0.1.2 → 0.1.3 |
| `JOB` | Vacancy and publication | 8 | 6 | 0.1.3 → 0.2.1 |
| `CVS` | CV intake | 8 | 7 | 0.2.1 |
| `CAN` | Candidate | 9 | 6 | 0.2.1 → 0.4.1 |
| `SCR` | Intake questionnaire and screening | 13 | 9 | 0.2.2 → 0.4.1 |
| `PIP` | Pipeline and stages | 8 | 8 | 0.2.2 → 0.4.1 |
| `ITV` | Interviews | 7 | 4 | 0.3.1 |
| `OFF` | Offer | 6 | 4 | 0.3.2 → 0.4.1 |
| `CTR` | Contract and hiring documents | 7 | 6 | 0.3.2 |
| `NOT` | Notifications | 5 | 3 | 0.4.1 |
| `RPT` | Reports | 7 | 4 | 0.4.1 |
| `SYS` | System: health, backup, update | 8 | 7 | 0.0.1 → 0.5.1 |

---

## TEN — Tenant, settings and license

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| TEN-01 | Store the organization record | Must | 0.0.1 | The tenant holds legal name, RFC, address, timezone, currency, phone and logo; a second tenant row exists in the schema and every query filters by `tenant_id` |
| TEN-02 | Configure sender identity and branding | Should | 0.4.1 | The organization name, logo and reply-to address appear in every outgoing email and in the application header without a deploy |
| TEN-03 | Configure operational settings without a deploy | Must | 0.1.1 | Offer validity days, retention months, SLA business days and the approval level count are editable per tenant and take effect on the next operation |
| TEN-04 | Isolate tenants at the database level | Must | 0.0.1 | A session bound to tenant A cannot read a row of tenant B even when the SQL is written without a filter; the isolation test proves it with two tenants |
| TEN-05 | Validate an offline license file | Must | 0.5.1 | An installation with a valid signed license starts and serves; an expired or altered license blocks sign-in with `LICENSE_INVALID` and never contacts a network endpoint |
| TEN-06 | Report tenant and version identity | Must | 0.0.1 | `GET /health/version` returns the tenant slug, application version and schema version without authentication |
| TEN-07 | Provision a tenant | Must | 1.0.0 | A provisioning call creates a tenant, its seed catalogs, its first administrator and its storage prefix, and the tenant can sign in immediately |

## IAM — Users, roles and session

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| IAM-01 | Sign in with email and password | Must | 0.0.1 | A valid pair returns a session token; an invalid one returns `INVALID_CREDENTIALS` without disclosing which field failed |
| IAM-02 | Lock an account after five failed attempts | Must | 0.0.1 | The sixth attempt inside a 15-minute window returns `ACCOUNT_LOCKED` regardless of the credential; at minute 16 a valid credential succeeds |
| IAM-03 | Seed the five fixed roles | Must | 0.1.1 | Roles Solicitante, Reclutador, Aprobador, Dirección and Administrador are seeded and cannot be created or deleted from the UI |
| IAM-04 | Assign several roles to one user | Must | 0.1.1 | A user holding Reclutador and Aprobador passes both guards; removing one role takes effect on the next request |
| IAM-05 | Enforce role and tenant scope on every endpoint | Must | 0.0.1 | Every endpoint declares its allowed roles; a request without the role returns `FORBIDDEN`; an inventory test fails when a route has no guard |
| IAM-06 | Manage user accounts | Must | 0.1.1 | Creating, deactivating and resetting a password are available; deactivation blocks new sign-ins and preserves authorship of past records |
| IAM-07 | Expire and rotate sessions | Must | 0.0.1 | An access token older than 8 hours is rejected with `UNAUTHORIZED`; a rotated refresh token cannot be reused, and reuse revokes the family |
| IAM-08 | Optional directory sign-in | Could | 1.0.0 | A tenant configured with an OIDC issuer signs in through it; a tenant without configuration keeps local sign-in |
| IAM-09 | Require MFA for administrators | Should | 0.5.1 | An administrator without a verified second factor cannot sign in; a non-administrator may enable it voluntarily |

## AUD — Audit trail

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| AUD-01 | Append critical actions to the audit log | Must | 0.1.1 | Approval decisions, role changes, publication records, stage moves, offer responses and contract registrations write an entry with actor, timestamp, entity and before/after values |
| AUD-02 | Query the audit log with filters | Could | 0.4.1 | Filtering by actor, entity, entity ID and date range returns exactly the matching entries, newest first |
| AUD-03 | Make the audit log immutable | Must | 0.1.1 | An UPDATE or DELETE on `audit_log` is rejected by the database, and the integration test asserts the rejection |
| AUD-04 | Inspect one entry with its snapshots | Could | 0.4.1 | An entry shows the before and after snapshots and the recorded reason when one exists |

## ORG — Organization and positions

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| ORG-01 | Maintain organizational units | Must | 0.1.1 | A unit holds name, code, parent unit and active flag, is unique per tenant by code, and can be nested at least three levels |
| ORG-02 | Maintain a position catalog | Must | 0.1.1 | A position holds title, code, unit and active flag; two positions may share a title in different units |
| ORG-03 | Declare the reporting line | Must | 0.1.1 | A position references its parent position; a position with no parent is the root of its line |
| ORG-04 | Resolve the direct manager of a position | Must | 0.1.2 | Given a position, the API returns the holder of its parent position; a root position returns the configured approver instead of an empty value |
| ORG-05 | Reject cycles in the reporting line | Must | 0.1.1 | Setting a position's parent to one of its own descendants returns `ORG_CYCLE` and leaves the line unchanged |
| ORG-06 | Deactivate units and positions preserving history | Should | 0.1.1 | A deactivated position cannot be chosen for a new vacancy and still resolves in every historical record that referenced it |
| ORG-07 | Maintain the staff roster | Must | 0.1.1 | An employee holds employee number, full name, work email, position, unit, hire date, status `active` or `terminated`, and an optional direct manager override; the employee number is unique per tenant |
| ORG-08 | Record a termination | Must | 0.1.2 | A termination requires a type (`voluntary` or `involuntary`), a date not in the future and a reason; recording it frees the position and is audited |
| ORG-09 | Let a manager request for a direct report | Must | 0.1.2 | A Solicitante may create a request on behalf of an employee whose reporting chain contains them; any other target returns `NOT_IN_REPORTING_CHAIN` |
| ORG-17 | Maintain the working calendar | Must | 2.0.8 | An organization declares its holidays; Saturday and Sunday never count, a missing calendar uses weekends only, and every time metric counts working days |
| ORG-10 | Link a replacement to a terminated employee | Must | 0.1.2 | A replacement request references the terminated employee, inherits their position and exit date, and the vacancy inherits the same position |
| ORG-11 | Prevent two active holders of a single-headcount position | Should | 0.1.2 | Assigning a second active employee to a position marked single-headcount returns `POSITION_OCCUPIED`; a position marked multi-headcount accepts several |
| ORG-12 | Import the roster from CSV | Should | 0.1.1 | A CSV import creates or updates employees by employee number, reports a per-row result and rejects the whole file when the header is incomplete |
| ORG-13 | Keep the roster change history | Could | 0.4.1 | Position and unit changes of an employee are listed with the previous value, the new value, the actor and the date |
| ORG-14 | Visualize the org chart in three modes | Must | 0.1.1 | The chart renders the same units, positions and active holders as a table, a tree and a graph; the graph opens collapsed at the company node; switching mode keeps the selected unit and does not reload the page; all three modes are reachable and operable with the keyboard alone |
| ORG-15 | Navigate the chart by unit and reporting line | Must | 0.1.1 | Selecting a unit scopes the chart to its descendants and shows their positions and holders; selecting a position highlights its full reporting chain upward and lists its direct reports; clearing the selection returns to the root |
| ORG-16 | Expand the graph one level per click | Must | 0.1.1 | Every click on a collapsed node reveals exactly one level of its children and nothing deeper; a node with hidden descendants shows their count; no expansion happens without a click, and the expanded set survives a mode switch |

## TPL — Catalogs: job, publication and documents

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| TPL-01 | Store a job template with its purpose and description | Must | 0.1.1 | A template holds name, purpose, description, unit and active flag; the description is required and the name is unique per tenant |
| TPL-02 | Store the responsibilities of a job template | Must | 0.1.1 | A template holds an ordered list of responsibilities; reordering persists and an empty list is rejected |
| TPL-03 | Store the salary band of a job template | Must | 0.1.1 | A template holds minimum and maximum gross monthly salary in the tenant currency; a maximum below the minimum returns `SALARY_BAND_INVALID` |
| TPL-04 | Reference the reporting position | Must | 0.1.1 | A template references one active position and the API returns that position's title in the template payload |
| TPL-05 | Store required skills for a job template | Must | 0.1.1 | A template holds zero or more skills, each with a name and a required flag |
| TPL-06 | Version a job template on edit | Must | 0.1.1 | Editing a template increments its version and records the author; existing vacancies keep the snapshot they were created with |
| TPL-07 | Maintain the publication channel catalog | Must | 0.1.1 | Channels LinkedIn, Indeed, Facebook and Otro are seeded per tenant with an active flag; a tenant can add a custom channel |
| TPL-08 | Maintain a publication template per channel | Must | 0.1.1 | A publication template holds channel, title pattern, body template, character limit and required fields; a rendered text over the limit is rejected with `PUBLICATION_TOO_LONG` |
| TPL-09 | Render a publication text from a template and a vacancy | Must | 0.1.3 | Rendering substitutes title, unit, salary band and responsibilities; every placeholder is replaced or the render fails with `TEMPLATE_PLACEHOLDER_UNKNOWN` |
| TPL-10 | Maintain the document type catalog | Must | 0.1.1 | Document types (identification, proof of address, tax record, degree, background check result, other) are seeded, and a tenant can add types with a retention flag |
| TPL-11 | Configure required and optional hiring documents per template | Must | 0.1.1 | A job template holds a set of document types, each marked required or optional; the same type cannot appear twice in one template |
| TPL-12 | Clone a job template | Could | 0.4.1 | Cloning creates an independent copy at version 1 with the same responsibilities, skills and document set, and an empty vacancy count |

## REQ — Headcount request and approval

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| REQ-01 | Create a request for a new position | Must | 0.1.2 | A request holds unit, job template, headcount, target start date and justification, and starts in state `draft` |
| REQ-02 | Create a replacement request | Must | 0.1.2 | A replacement request references a terminated employee record, copies the exit date from it and is linked to that employee's position; a replacement without a terminated employee returns `REPLACEMENT_EMPLOYEE_REQUIRED` |
| REQ-03 | Capture budget and justification | Must | 0.1.2 | A request records the monthly budget, the funding source and a justification of at least 40 characters; submitting without them returns `REQUEST_INCOMPLETE` |
| REQ-04 | Submit a request for approval | Must | 0.1.2 | Submitting moves `draft` to `pending_approval` and freezes the captured fields; a later edit requires returning to draft, which discards no approval |
| REQ-05 | Apply a two-level approval chain | Must | 0.1.2 | The direct manager of the position approves first, then the direction approver; a second-level decision before the first returns `APPROVAL_OUT_OF_ORDER` |
| REQ-06 | Reject with a reason and allow resubmission | Must | 0.1.2 | Rejection requires a reason of at least 10 characters and moves the request to `rejected`; resubmission creates a new approval round and keeps the previous one |
| REQ-07 | Cancel an approved request | Should | 0.1.2 | Cancelling an approved request without a vacancy moves it to `cancelled` with a reason; a request with a vacancy cannot be cancelled |
| REQ-08 | Keep an immutable approval trail | Must | 0.1.2 | Every decision records actor, role, decision, reason and timestamp, and the API exposes the trail in order |
| REQ-09 | Convert an approved request into one vacancy | Must | 0.1.3 | Converting an approved request creates exactly one vacancy and moves the request to `filled` only when that vacancy closes; a second conversion returns `REQUEST_ALREADY_CONVERTED` |

## JOB — Vacancy and publication

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| JOB-01 | Create a vacancy from an approved request | Must | 0.1.3 | A vacancy requires an approved request and a job template, and holds owner, unit, openings and target date |
| JOB-02 | Snapshot the job template into the vacancy | Must | 0.1.3 | The vacancy stores a copy of the template version at creation; editing the template afterwards does not change the vacancy |
| JOB-03 | Select the publication channels | Must | 0.1.3 | A vacancy holds one or more channels from the catalog, each with its publication template |
| JOB-04 | Record a publication | Must | 0.1.3 | A publication record holds channel, publication date, URL or reference and status `published`, `paused` or `closed`; a URL is required when the status is `published` |
| JOB-05 | Pause and close a vacancy | Should | 0.1.3 | Pausing blocks new applications and keeps the pipeline readable; closing requires the vacancy to be either filled or explicitly abandoned with a reason |
| JOB-06 | Mark internal or external visibility | Should | 0.1.3 | An internal vacancy is visible only to signed-in users; an external one is publishable and appears in the render output |
| JOB-07 | Attribute each applicant to a source channel | Must | 0.2.1 | Every application resolves to a source channel, either from the intake routing or from the recorded publication it arrived through |
| JOB-08 | Block a vacancy without a template | Must | 0.1.3 | Creating a vacancy without an active job template returns `VACANCY_TEMPLATE_REQUIRED` |

## CVS — CV intake

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| CVS-01 | Ingest CVs from a dedicated mailbox | Must | 0.2.1 | A configured IMAP account is polled on a schedule; each message with an attachment creates one intake and the mailbox is not modified |
| CVS-02 | Upload a CV manually | Must | 0.2.1 | A Reclutador can upload a PDF, DOCX or ODT up to 15 MB; the intake is created with the uploader as origin |
| CVS-03 | Deduplicate attachments by content hash | Must | 0.2.1 | The same file received twice creates one stored file and two intake records linked to it; the second intake is flagged `duplicate` |
| CVS-04 | Route an intake to a vacancy | Must | 0.2.1 | An intake can be routed by a per-vacancy address alias or manually by a Reclutador; an unrouted intake stays in the queue with status `unrouted` |
| CVS-05 | Store files behind a storage interface | Must | 0.2.1 | Files are written through `IStorage`; the local volume adapter serves a single-tenant install and the S3 adapter passes the same contract tests |
| CVS-06 | Validate type and size before acceptance | Must | 0.2.1 | An executable, a password-protected archive or a file over 15 MB is rejected with `FILE_REJECTED` and the reason; a rejected file is not stored |
| CVS-07 | Show an intake queue of unreconciled items | Must | 0.2.1 | The queue lists every intake without a candidate, oldest first, with sender, subject, received time and a one-click action to create or attach a candidate |
| CVS-08 | Record the message metadata | Should | 0.2.1 | An intake keeps sender address, subject, received timestamp and message identifier; the identifier is unique per tenant |

## CAN — Candidate

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| CAN-01 | Create a candidate profile from an intake | Must | 0.2.1 | Creating a candidate from an intake links both records and carries the sender's name and email when present |
| CAN-02 | Store contact data and source | Must | 0.2.1 | A candidate holds full name, email, phone, source channel and the originating intake; email is unique per tenant unless a merge is in progress |
| CAN-03 | Merge duplicate candidates | Should | 0.2.1 | Merging two candidates moves every application and document to the survivor, records the merge in the timeline, and leaves the absorbed record unreadable by the API |
| CAN-04 | Record the privacy notice acceptance | Must | 0.2.1 | A candidate cannot be created without recording the notice version and the acceptance timestamp; a candidate without it returns `CONSENT_REQUIRED` |
| CAN-05 | Erase a candidate on request | Must | 0.4.1 | Erasing anonymizes identifying fields, deletes the stored files, keeps the application history with an anonymous actor, and writes an audit entry |
| CAN-06 | Sweep candidates past retention | Must | 0.4.1 | A scheduled sweep anonymizes candidates with no interaction for the tenant retention period and reports the count it processed |
| CAN-07 | Block a candidate from contact | Could | 0.4.1 | A blocked candidate cannot receive notifications; creating an application for one returns `CANDIDATE_BLOCKED` |
| CAN-08 | Show the interaction timeline | Should | 0.2.1 | The timeline lists intakes, stage moves, interviews, offers and notes in chronological order with actor and timestamp |
| CAN-09 | Keep candidates outside the user authentication system | Must | 0.2.1 | A candidate has a separate portal session and never a user account; its token carries the portal audience and cannot reach an internal route, and an internal token cannot reach a portal route |

## SCR — Intake questionnaire and screening

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| SCR-01 | Define a general intake questionnaire | Must | 0.2.2 | A questionnaire holds a name, a scope `general` and a version; exactly one general questionnaire version per tenant is active at a time |
| SCR-02 | Add questions with type and requirement | Must | 0.2.2 | A question holds a code, an order, a type (yes/no, single choice, multiple choice, number, date, text), a prompt and a required flag; a required question with no answer blocks the screening result |
| SCR-03 | Show a question only when its condition holds | Must | 0.2.2 | A condition references a parent question, an operator and a value; a dependent question is hidden when the condition is false and its answer is not persisted |
| SCR-04 | Define job-specific questions per position template | Must | 0.2.2 | A questionnaire with scope `job` references one job template; a vacancy inherits the questionnaire of its template version, and a Driver template asks for a driving licence while a Developer template asks for certifications |
| SCR-05 | Attach questionnaires to a vacancy | Must | 0.2.2 | A vacancy references one general questionnaire version and one job questionnaire version, and the API returns the merged ordered list with each question's condition resolved |
| SCR-06 | Capture answers per application | Must | 0.2.2 | Answers are stored per application against the questionnaire version used; re-capturing replaces the previous answers and keeps a versioned screening decision |
| SCR-07 | Evaluate knockouts and red flags | Must | 0.2.2 | A knockout answer marks the screening result `failed`; a red-flag answer leaves the result unchanged and flags the application for review; the two flags are independent |
| SCR-08 | Version a questionnaire after it has been used | Must | 0.2.2 | Editing a questionnaire that has answers creates a new version and leaves existing applications evaluated against the version they used |
| SCR-09 | Record a screening decision with a reason | Must | 0.2.2 | Advancing or rejecting from screening requires a reason code from the seeded list; the decision is attributed and timestamped |
| SCR-10 | Attach a summary and notes to the screening | Should | 0.2.2 | A Reclutador can write a free-text summary and attach notes visible to the panel, both stored with author and timestamp |
| SCR-11 | Act on several candidates at once | Should | 0.2.2 | Selecting several applications and rejecting them applies one reason code to all and reports a per-candidate result; a failure on one does not roll back the others |
| SCR-12 | Use a rejection template per stage | Should | 0.4.1 | The rejection email is chosen by stage from the notification templates; a missing template falls back to the stage default |
| SCR-13 | Reopen a rejected candidate | Could | 0.4.1 | Reopening returns the application to its previous stage, records who reopened it and why, and does not delete the rejection |

## PIP — Pipeline and stages

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| PIP-01 | Seed eight configurable stages | Must | 0.2.2 | Stages Recepción, Filtro, Entrevista, Finalista, Oferta, Contratado, Rechazado and Retirado are seeded per tenant; the first six are ordered and configurable in name and position |
| PIP-02 | Move an application between stages | Must | 0.2.2 | A move records from, to, actor, timestamp and reason when required, and appends a transition row |
| PIP-03 | Enforce allowed transitions | Must | 0.2.2 | A move not declared in the transition table returns `STAGE_TRANSITION_INVALID` and changes nothing |
| PIP-04 | Apply a service level per stage | Must | 0.4.1 | Each ordered stage holds a business-day target; an application exceeding it is flagged overdue and appears in the SLA report |
| PIP-05 | Flag overdue applications | Must | 0.4.1 | The pipeline view marks overdue cards with the number of business days exceeded, and the count matches the report |
| PIP-06 | Show the pipeline per vacancy | Must | 0.2.2 | A vacancy shows its applications grouped by stage with candidate name, source, days in stage and screening result |
| PIP-07 | Require a reason to reject | Must | 0.2.2 | Rejecting without a reason code returns `REJECTION_REASON_REQUIRED`; the reason list is seeded and extensible per tenant |
| PIP-08 | Close the vacancy when the contract is registered | Must | 0.3.2 | Registering the contract moves the application to Contratado, decrements the open openings and closes the vacancy at zero, in one transaction |

## ITV — Interviews

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| ITV-01 | Schedule an interview | Must | 0.3.1 | An interview holds date and time, duration, mode (in person, phone, video), location or link, and at least one interviewer |
| ITV-02 | Detect interviewer conflicts | Should | 0.3.1 | Scheduling an interviewer who already has an overlapping interview returns `INTERVIEW_CONFLICT` listing the conflicting slot |
| ITV-03 | Capture structured feedback per interviewer | Must | 0.3.1 | Each interviewer submits five competency scores from 1 to 5, a recommendation and an optional comment; a second submission replaces the first and is versioned |
| ITV-04 | Compute the weighted scorecard | Must | 0.3.1 | The result is the weighted mean of submitted scores with the configured weights summing to 1; it is recomputed when a feedback version changes |
| ITV-05 | Export a calendar invitation | Should | 0.3.1 | `GET /interviews/{id}/ics` returns a valid calendar file with the summary, start, end and location, and no authentication token inside |
| ITV-06 | Reschedule or cancel with history | Should | 0.3.1 | Rescheduling keeps the previous slot in history; cancelling requires a reason and both actions notify the panel |
| ITV-07 | Compare finalists | Must | 0.3.1 | Two or more finalist applications can be compared side by side with screening result, weighted score, stage days and source |

## OFF — Offer

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| OFF-01 | Create an offer from the salary band | Must | 0.3.2 | An offer holds gross monthly salary, start date, contract type and benefits; it defaults to the template band midpoint |
| OFF-02 | Validate the offer against the band | Must | 0.3.2 | A salary outside the template band returns `OFFER_OUT_OF_BAND`; an Aprobador can override with a written reason and the override is audited |
| OFF-03 | Extend an offer with an expiry | Must | 0.3.2 | Extending sets the expiry to the configured business days and moves the offer to `extended`; an expiry in the past is rejected |
| OFF-04 | Record acceptance, decline or expiry | Must | 0.3.2 | Each response is recorded with timestamp and evidence; after expiry the offer moves to `expired` and accepting returns `OFFER_EXPIRED` |
| OFF-05 | Generate an offer letter | Should | 0.3.2 | The letter is a PDF rendered from the tenant template with the offer data, downloadable once the offer exists |
| OFF-06 | Expire offers automatically | Should | 0.4.1 | A scheduled job marks past-expiry extended offers as `expired` and writes one notification per offer, not one per run |

## CTR — Contract and hiring documents

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| CTR-01 | Evaluate the document checklist | Must | 0.3.2 | The checklist is built from the vacancy template's document set and shows each type as present, missing or optional, with the file when present |
| CTR-02 | Upload hiring documents | Must | 0.3.2 | A required or optional document uploads against the candidate and contract context, passes the same type and size validation as a CV, and is versioned |
| CTR-03 | Block the contract when a required document is missing | Must | 0.3.2 | Registering a contract with a missing required document returns `HIRING_DOCUMENTS_MISSING` listing every missing type |
| CTR-04 | Register the signed contract | Must | 0.3.2 | Registration stores the file, its content hash, the signature date, the signer name and the uploader, and moves the application to Contratado |
| CTR-05 | Verify the stored contract hash | Should | 0.3.2 | Reading the contract recomputes the hash and returns `CONTRACT_TAMPERED` when it differs from the registered value |
| CTR-06 | Close the vacancy on registration | Must | 0.3.2 | The vacancy closes when its openings reach zero, and the parent request moves to `filled` |
| CTR-07 | Record contract type and start date | Must | 0.3.2 | The contract holds type (permanent, temporary, internship, other) and start date, and the start date cannot precede the signature date |

## NOT — Notifications

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| NOT-01 | Maintain email templates per tenant | Must | 0.4.1 | A template holds key, locale, subject and body with variables; a missing variable renders as a visible placeholder rather than an empty string |
| NOT-02 | Notify the events of the process | Must | 0.4.1 | Receipt, rejection, interview invitation, offer and contract registration each produce one notification through the configured template |
| NOT-03 | Configure SMTP per tenant | Must | 0.4.1 | Host, port, user, password and sender are stored encrypted per tenant; a test send reports success or the SMTP error code |
| NOT-04 | Log every send with its status | Should | 0.4.1 | A log row holds template key, recipient, status `sent`, `failed` or `skipped`, attempt count and error detail |
| NOT-05 | Retry a failed send | Should | 0.4.1 | Retrying increments the attempt count, is capped at three, and a successful retry updates the same log row |
| NOT-06 | Keep an in-app centre per account | Must | 2.0.7 | An event with an internal recipient leaves one notice; only its owner lists and marks it read; the event catalogue decides whether it also travels by mail, and retention removes read notices and delivered mails |

## AGY - Agency

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| AGY-02 | Place a submitted candidate | Must | 2.1.0 | The contract of an accepted submission creates one placement with its start date and salary, visible to the agency and to the client |
| AGY-03 | Calculate the client fee | Must | 2.1.0 | The client percentage (15% default) is stored with the placement and the amount is the salary times the percentage, rounded to two decimals; the status is pending or paid |
| AGY-01 | Submit a candidate to a client | Must | 2.1.0 | One active submission per client and application; the agency sends and withdraws, the client accepts or rejects with a reason, and only the client of the submission answers it |

## RPT - Reports

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| RPT-01 | Report the hiring funnel | Must | 0.4.1 | For a date range the funnel shows the count at each stage and the conversion rate between consecutive stages |
| RPT-02 | Report time to fill | Must | 0.4.1 | Time to fill is the business days from request approval to contract registration, per vacancy and averaged, excluding vacancies not yet filled |
| RPT-03 | Report cost per hire | Should | 0.4.1 | A vacancy records its publication cost and the report divides total cost by hires in the period, showing zero-cost hires explicitly |
| RPT-04 | Report source effectiveness | Must | 0.4.1 | Per source channel the report shows applications, interviews, hires and hire rate; the sum of applications equals the pipeline total |
| RPT-05 | Report SLA compliance | Must | 0.4.1 | Per stage the report shows target days, median actual days and the share of applications within target |
| RPT-06 | Report rejection reasons | Should | 0.4.1 | Rejections are grouped by reason code and stage, with counts that sum to the rejected total for the range |
| RPT-07 | Report terminations by type and unit | Should | 0.4.1 | Terminations in the range are counted by voluntary and involuntary, by unit and by month; the sum equals the roster transitions recorded in the same period |

## SYS — System: health, backup, update

| ID | Requirement | Priority | Release | Acceptance criterion |
| :--- | :--- | :--- | :--- | :--- |
| SYS-01 | Expose liveness and readiness | Must | 0.0.1 | `GET /health/live` returns 200 while the process runs; `GET /health/ready` returns 200 only with the database reachable and 503 within five seconds when it is not |
| SYS-02 | Back up daily to a configured destination | Must | 0.0.1 | A daily dump runs at the configured hour, lands in the configured directory, and a retention rule prunes old copies while keeping the last 30 |
| SYS-03 | Rehearse a timed restore | Must | 0.0.1 | A restore into a clean host is executed, timed and logged; the log states the measured duration and the row counts recovered |
| SYS-04 | Apply a versioned update package | Must | 0.5.1 | An update package carries its schema version, applies pending migrations on start, and refuses to start when the database is ahead of the binary with `SCHEMA_AHEAD` |
| SYS-05 | Roll back an update | Must | 0.5.1 | The previous binary plus the pre-update backup restore the service, and the procedure is written with the exact commands and a measured duration |
| SYS-06 | Install as a service on a clean host | Must | 0.5.1 | A documented install on a clean Windows Server or Linux host produces a running service reachable over HTTPS in under 60 minutes, with no Docker and no internet dependency |
| SYS-07 | Activate offline | Must | 0.5.1 | Activation reads a license file from disk; the application never opens an outbound connection to validate it, proved by running with egress blocked |
| SYS-08 | Export tenant data on demand | Could | 0.4.1 | An administrator can export candidates, applications and contracts as CSV plus the stored files as a zip, with a manifest of counts |

---

## Declared exclusions

These are not requirements, and they are written down so they do not become one by accident. None carries an ID.

| Exclusion | Why | Revisit when |
| :--- | :--- | :--- |
| Candidate self-service portal with accounts | Changes the authentication model, adds consent flows and a public attack surface (P27) | A client pays for it |
| Candidate-facing questionnaire platform | The recruiter captures the answers in v0.2; a separate platform where the applicant answers can reuse the same questionnaire definition (P38) | After v1.0, as its own product |
| Direct publishing through job-board APIs | Partner approval and contracts with LinkedIn and Indeed; Facebook has no public jobs API (P35) | Two clients ask for it |
| Resume parsing with a language model | Needs a model, a fallback and an accuracy target; useful only after intake volume exists (P26) | Intake exceeds 200 CVs a month |
| Legal e-signature inside the system | Advanced signature, timestamping and evidence retention are a separate regulated product (P04) | A client's legal team rejects a registered signed PDF |
| Payroll and onboarding handoff | Different bounded context, different legal obligations (P06) | After v1.0 |
| Native mobile application | Responsive web covers the recruiter's real device | Never, unless a client requires offline capture |
| Multi-language interface | One language, one set of templates, half the QA surface (P13) | A client outside Mexico signs |
| Background-check provider integration | Contractual and legal, not technical | A client names its provider |
