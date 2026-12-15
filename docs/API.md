# API

One contract, one version prefix, one error envelope. 240 operations, all declared in [`api/openapi.yaml`](api/openapi.yaml) before implementation.

**Related:** [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`ARCHITECTURE.md`](ARCHITECTURE.md) · [`SCHEMA.md`](SCHEMA.md) · [`SECURITY.md`](SECURITY.md) · [`SPEC.md`](SPEC.md)

---

## 1. Contract rules

| Rule | Decision |
| :--- | :--- |
| Base path | `/api/v1`. A breaking change creates `/api/v2`; additive fields never do |
| Transport | HTTPS only. A plain HTTP request is redirected, never served (NFR-4.1) |
| Auth | Bearer JWT, 8-hour access token, rotated refresh token. No API keys in v1.0 |
| Tenancy | Resolved from the session. The client never sends a tenant identifier |
| Pagination | Most lists use `?skip=0&take=50` with an array response. The audit log, requests, candidates and vacancies also accept `?cursor=<id of the last row>` for keyset paging; `cursor` and `skip` are mutually exclusive. User administration uses `?page=1&size=50` with `{ items, total, page, size }` |
| Filtering | Explicit query parameters per operation. No generic query language |
| Idempotency | Mutating operations that can be retried by the worker accept `Idempotency-Key` |
| Concurrency | Entities that two users can edit carry `version`; a stale `If-Match` returns `CONFLICT` |
| Errors | `{ code, message, field?, correlationId }`, one permanent code per condition |
| Dates | ISO 8601. Instants in UTC with `Z`; business dates as `YYYY-MM-DD` |
| Money | Decimal as a string, four decimals, tenant currency implied |
| File uploads | `multipart/form-data`, one file per request, 15 MB cap |
| Deletion | No `DELETE` on business records. Removing a question is part of the questionnaire edit; everything else changes state |

**No realtime channel.** The product has no websocket and no server-sent events in v1.0. A recruiter sees another's change on the next request. This is a decision, not an omission: the process is measured in days, and a push channel would add a second transport to operate for no user (ADR-0006).

## 2. Operation inventory

| Operation | Release | Purpose |
| :--- | :--- | :--- |
| `POST /auth/login` | 0.1.1 | Credential exchange; session, MFA challenge or enrollment ticket |
| `POST /auth/mfa/enroll` | 0.5.1 | Start second-factor enrollment |
| `POST /auth/mfa/confirm` | 0.5.1 | Confirm the factor with a code |
| `POST /auth/mfa/verify` | 0.5.1 | Verify the code and open the session |
| `GET /auth/oidc/status` | 1.0.0 | Whether the tenant has a directory |
| `GET /auth/oidc/start` | 1.0.0 | Redirect to the directory with state and PKCE |
| `GET /auth/oidc/callback` | 1.0.0 | Validate the response and leave a one-time ticket |
| `POST /auth/oidc/exchange` | 1.0.0 | Consume the ticket and open the session, or return the MFA challenge of an account with a local factor |
| `POST /auth/refresh` | 0.1.1 | Rotate the refresh token |
| `POST /auth/invitations/accept` | 2.0.1 | Accept an invitation and choose the password |
| `POST /auth/logout` | 0.1.1 | Revoke the session family |
| `POST /auth/change-password` | 1.2.0 | Change the own password and revoke every other session |
| `GET /auth/me` | 0.1.1 | Current user, roles, permissions and mustChangePassword |
| `GET /users` | 0.1.1 | List accounts |
| `POST /users` | 0.1.1 | Create an account |
| `GET /users/{id}` | 0.1.1 | Read one account |
| `PATCH /users/{id}` | 0.1.1 | Update, or request deactivation for a second administrator |
| `POST /users/{id}/reset-password` | 0.1.1 | Issue a temporary credential |
| `PUT /users/{id}/roles` | 0.1.1 | Replace the role set |
| `GET /admin-approvals` | 1.1.0 | Pending or decided destructive-action requests |
| `POST /admin-approvals/{id}/approve` | 1.1.0 | Approve and execute a destructive action as a second administrator |
| `POST /admin-approvals/{id}/reject` | 1.1.0 | Reject a destructive action with its reason |
| `GET /roles` | 0.1.1 | The five seeded roles |
| `GET /organizations` | 2.0.1 | Organizations the signed-in account can see |
| `POST /organizations/{id}/import` | 2.0.1 | Import units, positions and employees of one organization |
| `GET /organizations/{id}/business-calendar` | 2.0.8 | The working calendar of the organization |
| `PUT /organizations/{id}/business-calendar` | 2.0.8 | Replace the holidays of the organization |
| `GET /settings` | 0.1.1 | Tenant settings |
| `PATCH /settings` | 0.1.1 | Update settings |
| `POST /settings/smtp/test` | 0.4.1 | Test the SMTP settings |
| `GET /license` | 0.5.1 | License state, seats and exact dates |
| `POST /license/activate` | 0.5.1 | Activate a signed licence file |
| `GET /audit` | 0.4.1 | Query the audit log |
| `GET /audit/{id}` | 0.4.1 | One entry with snapshots |
| `GET /org-units` | 0.1.1 | Unit tree |
| `POST /org-units` | 0.1.1 | Create a unit |
| `PATCH /org-units/{id}` | 0.1.1 | Rename, reparent, deactivate |
| `GET /positions` | 0.1.1 | Positions with reporting line |
| `POST /positions` | 0.1.1 | Create a position |
| `PATCH /positions/{id}` | 0.1.1 | Update a position |
| `GET /org-chart` | 0.1.1 | Units, positions and active holders as a scoped tree |
| `GET /employees` | 0.1.1 | Staff roster |
| `POST /employees` | 0.1.1 | Add an employee |
| `POST /employees/import` | 0.1.1 | CSV import |
| `GET /employees/{id}` | 0.1.1 | Employee with manager and history |
| `PATCH /employees/{id}` | 0.1.1 | Update assignment |
| `POST /employees/{id}/terminate` | 0.1.2 | Record a termination |
| `GET /job-templates` | 0.1.1 | Job templates |
| `POST /job-templates` | 0.1.1 | Create with responsibilities, skills, band and documents |
| `GET /job-templates/{id}` | 0.1.1 | Template with current version |
| `PATCH /job-templates/{id}` | 0.1.1 | Edit, producing a new version |
| `POST /job-templates/{id}/clone` | 0.4.1 | Clone at version 1 |
| `PUT /job-templates/{id}/documents` | 0.1.1 | Replace the document set |
| `GET /publication-channels` | 0.1.1 | Channel catalog |
| `POST /publication-channels` | 0.1.1 | Add a channel |
| `PATCH /publication-channels/{id}` | 0.1.1 | Rename or deactivate |
| `GET /publication-templates` | 0.1.1 | Templates per channel |
| `POST /publication-templates` | 0.1.1 | Create a template |
| `PATCH /publication-templates/{id}` | 0.1.1 | Edit a template |
| `GET /document-types` | 0.1.1 | Hiring document types |
| `POST /document-types` | 0.1.1 | Add a type |
| `GET /requests` | 0.1.2 | Headcount requests |
| `GET /requests/summary` | 2.2 | Counts for the inbox tabs |
| `POST /requests` | 0.1.2 | Create new or replacement |
| `GET /requests/{id}` | 0.1.2 | Request with approval trail |
| `POST /requests/{id}/submit` | 0.1.2 | Submit for approval |
| `GET /requests/{id}/assignment` | 2.0.1 | Active recruiter assignment |
| `POST /requests/{id}/assignment` | 2.0.1 | Assign or reassign an approved request |
| `POST /requests/{id}/termination/cancel` | 2.0.6 | Cancel an approved departure dated ahead |
| `POST /requests/{id}/termination/reschedule` | 2.0.6 | Move an approved departure to another day |
| `GET /requests/{id}/timeline` | 2.0.1 | Normalized timeline of the request |
| `GET /assignments/queue` | 2.0.1 | Approved requests without a recruiter |
| `GET /assignments/load` | 2.0.1 | Active assignments per recruiter |
| `GET /assignments/recruiters` | 2.0.1 | Recruiter options |
| `GET /portal/session` | 2.0.2 | Candidate behind a portal token |
| `POST /portal/auth` | 2.0.2 | Portal sign-in with access id and CURP |
| `GET /portal/record` | 2.0.2 | Candidate record with masked identifiers, progress and finalist state |
| `GET /portal/progress` | 2.0.2 | Record progress, next step and finalist state |
| `GET /portal/contract` | 2.0.6 | Signing appointment and registered contract |
| `PUT /portal/record` | 2.0.2 | Save the personal data of the candidate record |
| `GET /portal/photo` | 2.0.2 | Current candidate photo |
| `PUT /portal/photo` | 2.0.2 | Upload or replace the candidate photo |
| `GET /candidates/{id}/photo` | 2.0.2 | Current candidate photo for RH |
| `PUT /candidates/{id}/photo` | 2.0.2 | Upload or replace the candidate photo for RH |
| `POST /portal/documents` | 2.0.2 | Upload a pending document version |
| `GET /health/questionnaires` | 2.0.3 | Questionnaire versions |
| `GET /health/questionnaires/{id}` | 2.0.3 | One questionnaire version |
| `POST /health/questionnaires` | 2.0.3 | Create the next draft version |
| `POST /health/questionnaires/{id}/publish` | 2.0.3 | Publish a draft |
| `POST /health/questionnaires/{id}/retire` | 2.0.3 | Retire the published version |
| `POST /health/questionnaires/{id}/questions` | 2.0.3 | Add a question to the draft |
| `PATCH /health/questions/{id}` | 2.0.3 | Update a question of the draft |
| `POST /health/questions/{id}/options` | 2.0.3 | Add an option to a question |
| `PATCH /health/options/{id}` | 2.0.3 | Update an option of the draft |
| `GET /health/rules` | 2.0.3 | Rules that open procedures |
| `POST /health/rules` | 2.0.3 | Create a rule |
| `PATCH /health/rules/{id}` | 2.0.3 | Update a rule |
| `GET /health/rules/preview` | 2.0.3 | What an answer would open |
| `POST /health/questions/{id}/conditions` | 2.0.3 | Make a question visible or required after a parent answer |
| `DELETE /health/conditions/{id}` | 2.0.3 | Remove a condition from the draft |
| `POST /health/questionnaires/{id}/resolve` | 2.0.3 | Visibility and missing answers for a set of answers |
| `GET /portal/health` | 2.0.3 | Published health questionnaire and candidate answers |
| `PUT /portal/health` | 2.0.3 | Save health draft or submit |
| `GET /candidates/{id}/health` | 2.0.3 | Health record for RH; the read is logged |
| `GET /health/procedures` | 2.0.3 | Open and attended procedures of the queue |
| `GET /health/procedures/{id}` | 2.0.3 | One procedure with its consultation log |
| `PATCH /health/procedures/{id}` | 2.0.3 | Priority, responsible or note of an open procedure |
| `POST /health/procedures/{id}/attend` | 2.0.3 | Attend the procedure with its note |
| `GET /health/access-log` | 2.0.3 | Append-only log of health reads, RH/Admin only |
| `GET /health/dashboard` | 2.0.3 | Progress, distribution, rules and procedures in one snapshot |
| `GET /health/export` | 2.0.3 | Excel of answers and procedures with the dashboard filters |
| `GET /request-approvers` | 2.0.4 | Fixed approvers by unit or organization |
| `GET /request-approvers/accounts` | 2.0.4 | Active accounts with the Aprobador role |
| `POST /request-approvers` | 2.0.4 | Add a fixed approver |
| `PATCH /request-approvers/{id}` | 2.0.4 | Change level, account or active flag |
| `DELETE /request-approvers/{id}` | 2.0.4 | Deactivate a fixed approver |
| `DELETE /requests/{id}/schedule` | 2.0.4 | Cancel a scheduled send |
| `GET /job-templates/{id}/interview-stages` | 2.0.5 | Stages of a job profile or the global catalog |
| `POST /job-templates/{id}/interview-stages` | 2.0.5 | Add a stage to a job profile |
| `PATCH /interview-stages/{id}` | 2.0.5 | Change a stage |
| `DELETE /interview-stages/{id}` | 2.0.5 | Deactivate a stage |
| `GET /applications/{id}/interview-evaluator` | 2.0.5 | Hierarchy evaluator a stage proposes |
| `GET /interviews/{id}/proposals` | 2.0.5 | Dates offered for an interview |
| `POST /interviews/{id}/proposals` | 2.0.5 | Offer another date |
| `POST /interview-proposals/{id}/response` | 2.0.5 | Accept or reject a date |
| `POST /interviews/{id}/result` | 2.0.5 | Record passed or failed with a note |
| `GET /applications/{id}/finalist` | 2.0.5 | Finalist of the application |
| `POST /applications/{id}/finalist` | 2.0.5 | Propose the finalist |
| `POST /finalists/{id}/confirm` | 2.0.5 | Confirm the finalist |
| `POST /finalists/{id}/validate` | 2.0.5 | Validate the finalist (RH/Admin) |
| `POST /finalists/{id}/reject` | 2.0.5 | Reject with a reason; returns the application and leaves the bitácora |
| `GET /applications/{id}/finalist/checklist` | 2.0.5 | Nine validation points with their reason |
| `GET /portal/documents` | 2.0.2 | Document checklist of the candidate |
| `POST /candidates/{id}/documents` | 2.0.2 | Upload a pending document version for RH |
| `GET /candidates/{id}/documents` | 2.0.2 | Document checklist of the candidate |
| `POST /candidates/{id}/documents/{documentId}/review` | 2.0.2 | Approve or reject a candidate document |
| `POST /candidates/{id}/portal-access` | 2.0.2 | Issue and send the candidate portal link |
| `GET /candidates/{id}/record` | 2.0.2 | Candidate record with masked identifiers and progress |
| `POST /requests/{id}/decision` | 0.1.2 | Approve or reject at the current level |
| `POST /requests/{id}/cancel` | 0.1.2 | Cancel with a reason |
| `POST /requests/{id}/vacancy` | 0.1.3 | Convert into a vacancy |
| `GET /vacancies` | 0.1.3 | Vacancy list |
| `POST /vacancies` | 0.1.3 | Create from request and template |
| `GET /vacancies/{id}` | 0.1.3 | Vacancy with snapshot and publications |
| `PATCH /vacancies/{id}` | 0.1.3 | Openings, target date, visibility |
| `POST /vacancies/{id}/channels` | 0.1.3 | Select a channel |
| `POST /vacancies/{id}/publications` | 0.1.3 | Render and record a publication |
| `POST /vacancies/{id}/pause` | 0.1.3 | Pause or resume |
| `POST /vacancies/{id}/close` | 0.1.3 | Close filled or abandoned |
| `GET /vacancies/{id}/pipeline` | 0.2.2 | Applications by stage |
| `PUT /vacancies/{id}/questionnaires` | 0.2.2 | Attach questionnaire versions |
| `GET /vacancies/{id}/questionnaires` | 0.2.2 | Effective questionnaires |
| `GET /vacancies/{id}/finalists` | 0.3.1 | Finalist comparison, with the state of each finalist |
| `GET /pipeline-stages` | 0.4.1 | Stage list with SLA |
| `PATCH /pipeline-stages/{id}` | 0.4.1 | Rename, reorder or set SLA |
| `GET /intakes` | 0.2.1 | Intake queue |
| `POST /intakes/upload` | 0.2.1 | Manual upload |
| `POST /intakes/{id}/route` | 0.2.1 | Route to a vacancy and candidate |
| `POST /intakes/{id}/reject` | 0.2.1 | Reject an intake |
| `POST /intake-mailbox/sync` | 0.2.1 | Poll the mailbox now |
| `GET /candidates` | 0.2.1 | Search candidates |
| `POST /candidates` | 0.2.1 | Create from an intake with consent |
| `GET /candidates/{id}` | 0.2.1 | Candidate with applications and timeline |
| `PATCH /candidates/{id}` | 0.2.1 | Update or block |
| `POST /candidates/{id}/merge` | 0.2.1 | Merge a duplicate |
| `POST /candidates/{id}/erase` | 0.4.1 | Request anonymization for a second administrator to approve |
| `GET /questionnaires` | 0.2.2 | Questionnaire list |
| `POST /questionnaires` | 0.2.2 | Create general or job questionnaire |
| `GET /questionnaires/{id}` | 0.2.2 | Questionnaire with questions and conditions |
| `PATCH /questionnaires/{id}` | 0.2.2 | Edit, versioning when used |
| `POST /applications/{id}/screen` | 0.2.2 | Capture answers and derive the result |
| `POST /applications/{id}/move` | 0.2.2 | Move stage |
| `POST /applications/{id}/reject` | 0.2.2 | Reject with a reason |
| `POST /applications/reject` | 0.2.2 | Reject a selection with one reason |
| `POST /applications/{id}/reopen` | 0.4.1 | Reopen |
| `GET /applications/{id}/interviews` | 0.3.1 | Interviews |
| `POST /applications/{id}/interviews` | 0.3.1 | Schedule with a panel |
| `PATCH /interviews/{id}` | 0.3.1 | Reschedule with a reason (previous slot in the history) or cancel |
| `POST /interviews/{id}/feedback` | 0.3.1 | Submit feedback |
| `GET /interviews/{id}/ics` | 0.3.1 | Calendar file |
| `GET /interviewers` | 0.3.1 | Accounts that can sit on a panel |
| `GET /competencies` | 0.3.1 | Weighted competencies |
| `GET /interviews` | 0.3.1 | Interview agenda by day, with stage, result, panel and the day filter |
| `POST /applications/{id}/offer` | 0.3.2 | Create an offer |
| `GET /applications/{id}/offer` | 0.3.2 | Read the offer of an application |
| `GET /offers/{id}` | 0.3.2 | Read an offer |
| `POST /offers/{id}/extend` | 0.3.2 | Extend with expiry |
| `POST /offers/{id}/response` | 0.3.2 | Accept or decline |
| `GET /offers/{id}/letter` | 0.3.2 | Offer letter PDF |
| `GET /applications/{id}/documents` | 0.3.2 | Document checklist |
| `POST /applications/{id}/documents` | 0.3.2 | Upload a hiring document |
| `GET /contract-templates` | 2.0.6 | Contract templates, active and retired |
| `POST /contract-templates` | 2.0.6 | Create a contract template |
| `PATCH /contract-templates/{id}` | 2.0.6 | Change or retire a contract template |
| `GET /client-submissions` | 2.1.0 | The submissions of one client organization |
| `GET /placements` | 2.1.0 | Placements with client, salary and fee |
| `GET /applications/{id}/placement` | 2.1.0 | The placement of the application |
| `PATCH /placements/{id}/fee` | 2.1.0 | Mark the fee pending or paid |
| `GET /reports/clients` | 2.1.0 | Submissions, placements and fees per client |
| `GET /reports/clients/export` | 2.1.0 | The client report as an XLSX |
| `POST /organizations/{id}/client-users` | 2.1.0 | Create an account for the client organization |
| `GET /organizations/{id}/client-profile` | 2.1.0 | The client's fee percentage and contact |
| `PUT /organizations/{id}/client-profile` | 2.1.0 | Change the client's fee percentage or contact |
| `GET /applications/{id}/client-submissions` | 2.1.0 | Submissions of the application, newest first |
| `POST /applications/{id}/client-submissions` | 2.1.0 | Send the application to a client |
| `POST /client-submissions/{id}/accept` | 2.1.0 | Accept the submission as the client |
| `POST /client-submissions/{id}/reject` | 2.1.0 | Reject the submission with a reason |
| `POST /client-submissions/{id}/withdraw` | 2.1.0 | Withdraw the submission from the agency |
| `GET /applications/{id}/signing-appointments` | 2.0.6 | Signing appointments with their history |
| `POST /applications/{id}/signing-appointments` | 2.0.6 | Schedule the signing appointment |
| `POST /signing-appointments/{id}/reschedule` | 2.0.6 | Move the appointment, keeping the previous one |
| `POST /signing-appointments/{id}/cancel` | 2.0.6 | Cancel with a reason |
| `POST /applications/{id}/contract` | 0.3.2 | Register the signed contract from its appointment, with template and temporary end date |
| `GET /contracts/{id}` | 0.3.2 | Contract record |
| `GET /contracts/{id}/verify` | 0.3.2 | Recompute the hash |
| `GET /notification-templates` | 0.4.1 | Email templates |
| `POST /notification-templates` | 0.4.1 | Create a template |
| `PATCH /notification-templates/{id}` | 0.4.1 | Edit a template |
| `GET /notifications/log` | 0.4.1 | Delivery log |
| `GET /in-app-notifications` | 2.0.7 | The account's notices and unread count |
| `GET /in-app-notifications/unread-count` | 2.0.7 | Unread notices of the account |
| `POST /in-app-notifications/{id}/read` | 2.0.7 | Mark one notice as read |
| `POST /in-app-notifications/read-all` | 2.0.7 | Mark every notice as read |
| `GET /notification-events` | 2.0.7 | The event catalogue and its channels |
| `PATCH /notification-events/{key}` | 2.0.7 | Change the channels of an event |
| `POST /notifications/{id}/retry` | 0.4.1 | Retry a failed send |
| `POST /exports` | 0.4.1 | Data export with manifest |
| `GET /reports/funnel` | 0.4.1 | Funnel and conversion |
| `GET /reports/time-to-fill` | 0.4.1 | Days from approval to contract |
| `GET /reports/cost-per-hire` | 0.4.1 | Cost divided by hires |
| `GET /reports/sources` | 0.4.1 | Effectiveness per channel |
| `GET /reports/time-metrics` | 2.0.8 | Response, aging, stage duration and time to fill |
| `GET /reports/time-metrics/export` | 2.0.8 | The same dashboard as an XLSX |
| `GET /reports/sla` | 0.4.1 | Stage compliance |
| `GET /reports/rejections` | 0.4.1 | Rejections by reason |
| `GET /reports/terminations` | 0.4.1 | Terminations by type and unit |
| `GET /search` | Unreleased | Requests by folio and candidates, vacancies and employees by name, email, number or position, accent-insensitive |
| `GET /health/live` | 0.1.1 | Liveness |
| `GET /health/ready` | 0.1.1 | Readiness with database check |
| `GET /health/version` | 0.1.1 | Host-resolved tenant, application and schema version |

## 3. Error codes

Permanent. A code is never reused for a different condition, and an HTTP status is derived from the family, never chosen at the call site.

| Family | HTTP | Codes |
| :--- | :--- | :--- |
| Authentication | 401 | `INVALID_CREDENTIALS`, `ACCOUNT_LOCKED`, `UNAUTHORIZED`, `TOKEN_EXPIRED`, `TOKEN_REUSED` |
| Authorization | 403 | `FORBIDDEN`, `NOT_IN_REPORTING_CHAIN`, `MFA_ENROLLMENT_REQUIRED`, `PASSWORD_CHANGE_REQUIRED` |
| Validation | 422 | `VALIDATION_FAILED`, `REQUEST_INCOMPLETE`, `SALARY_BAND_INVALID`, `PUBLICATION_TOO_LONG`, `TEMPLATE_PLACEHOLDER_UNKNOWN`, `QUESTION_CONDITION_INVALID`, `QUESTION_ANSWER_REQUIRED`, `REJECTION_REASON_REQUIRED`, `OFFER_OUT_OF_BAND`, `HIRING_DOCUMENTS_MISSING`, `CANDIDATE_DOCUMENTS_INCOMPLETE`, `TERMINATION_INVALID`, `REPLACEMENT_EMPLOYEE_REQUIRED`, `CSV_HEADER_INVALID`, `CHART_TOO_LARGE` |
| State | 409 | `REQUEST_STATE_INVALID`, `APPROVAL_OUT_OF_ORDER`, `REQUEST_ALREADY_CONVERTED`, `VACANCY_STATE_INVALID`, `STAGE_TRANSITION_INVALID`, `INTERVIEW_CONFLICT`, `OFFER_EXPIRED`, `CONTRACT_TAMPERED`, `CANDIDATE_HAS_ACTIVE_APPLICATION`, `POSITION_OCCUPIED`, `RETRY_LIMIT_REACHED`, `CONFLICT`, `ORG_CYCLE` |
| Resource | 404 | `NOT_FOUND` |
| Uniqueness | 409 | `EMAIL_ALREADY_EXISTS`, `EMPLOYEE_NUMBER_TAKEN` |
| Upload | 422 | `FILE_REJECTED`, `STORAGE_QUOTA_EXCEEDED` |
| Consent and blocking | 422 | `CONSENT_REQUIRED`, `CANDIDATE_BLOCKED` |
| Licensing | 400 | `LICENSE_INVALID` |
| Operation | 503 | `SCHEMA_AHEAD`, `DATABASE_UNAVAILABLE` |
| Rate limiting | 429 | `RATE_LIMITED` (the `Retry-After` header carries the retry delay in seconds) |

`VALIDATION_FAILED` carries a `field` and never a stack trace. Every response carries `correlationId`; the same value appears in the log line, which is how a user report becomes a log search (NFR-6.3).

## 4. Versioning and compatibility

| Change | Allowed in `/v1` |
| :--- | :--- |
| New optional field in a response | Yes |
| New endpoint | Yes |
| New optional request field | Yes |
| New enum value in a response | Yes, if the client tolerates unknown values; documented per enum |
| Renamed or removed field | No |
| New required request field | No |
| Changed meaning of an existing field | No |

The version policy is enforced by the contract test suite (NFR-8.2): the previous release's contract is kept under `docs/api/archive/` from v1.0 and the test diffs the two.

## 5. Operational endpoints

`/health/live` answers without touching the database. `/health/ready` opens a connection and runs `select 1` with a two-second timeout. `/health/version` is unauthenticated and returns the tenant the host resolves to, the application version and the applied migration name - it exists so a support call can start with one URL instead of a remote session. An unknown host answers `TENANT_NOT_FOUND`.
