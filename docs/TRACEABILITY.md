# Traceability

Requirement to endpoint, table and test, in both directions. A requirement with no endpoint is declared as internal or it is undesigned. An endpoint with no requirement is scope creep.

**Related:** [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`API.md`](API.md) · [`SCHEMA.md`](SCHEMA.md) · [`TASKS.md`](TASKS.md) · [`NFR.md`](NFR.md)

---

## 1. Functional requirements

### TEN — Tenant, settings and license

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| TEN-01 | `GET /settings` `PATCH /settings` `GET /organizations` `POST /organizations/{id}/import` | tenant, organization, organization_membership | integration: settings round trip; organization scope; structure import |
| TEN-02 | `PATCH /settings` | tenant | integration: branding in the rendered mail |
| TEN-03 | `GET /settings` `PATCH /settings` | tenant_setting | integration: validity and retention applied |
| TEN-04 | internal — row-level security | every tenant table | integration: two tenants, unfiltered query |
| TEN-05 | `GET /license` `POST /license/activate` | license | integration: expired and tampered licence |
| TEN-06 | `GET /health/version` | tenant | e2e: version endpoint |
| TEN-07 | `GET /health/version` | tenant, tenant_setting, tenant_host, role, pipeline_stage | integration: host resolves tenant; provision then sign in |

### IAM — Users, roles and session

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| IAM-01 | `POST /auth/login` | user_account | integration: valid and invalid credential |
| IAM-02 | `POST /auth/login` | user_account | integration: clock advanced to the sixth attempt |
| IAM-03 | `GET /roles` | role | integration: six roles seeded (the five of 1.x plus the Gerente de RH of V2) |
| IAM-04 | `PUT /users/{id}/roles` `GET /auth/me` | user_role, role | integration: two roles pass both guards |
| IAM-05 | internal — endpoint inventory test | role, user_role | architecture: route without a role fails |
| IAM-06 | `GET /users` `POST /users` `GET /users/{id}` `PATCH /users/{id}` `POST /users/{id}/reset-password` `POST /auth/invitations/accept` | user_account, user_invitation | integration: deactivate blocks sign-in; invitation activates the account |
| IAM-07 | `POST /auth/refresh` `POST /auth/logout` | refresh_token | integration: replay revokes the family |
| IAM-08 | `GET /auth/oidc/status` `GET /auth/oidc/start` `GET /auth/oidc/callback` `POST /auth/oidc/exchange` | tenant_setting, oidc_login, user_account | integration: directory flow with a stub provider |
| IAM-09 | `POST /auth/mfa/enroll` `POST /auth/mfa/confirm` `POST /auth/mfa/verify` | user_account | integration: admin without MFA refused; e2e: enrollment and code step |

### AUD — Audit trail

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| AUD-01 | internal — audit writer | audit_log | integration: each critical action writes one entry |
| AUD-02 | `GET /audit` | audit_log | integration: filters return exact set |
| AUD-03 | internal — database trigger | audit_log | integration: UPDATE rejected |
| AUD-04 | `GET /audit/{id}` | audit_log | integration: diff snapshot |

### ORG — Organization, positions and roster

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| ORG-01 | `GET /org-units` `POST /org-units` `PATCH /org-units/{id}` | org_unit | integration: three-level tree |
| ORG-02 | `GET /positions` `POST /positions` `PATCH /positions/{id}` | position | integration: same title, two units |
| ORG-03 | `PATCH /positions/{id}` | position | integration: parent assigned |
| ORG-04 | `GET /positions` | position, employee | integration: manager resolved from parent holder |
| ORG-05 | `PATCH /positions/{id}` | position | integration: cycle rejected |
| ORG-06 | `PATCH /org-units/{id}` `PATCH /positions/{id}` | org_unit, position | integration: deactivated keeps history |
| ORG-07 | `GET /employees` `POST /employees` `GET /employees/{id}` `PATCH /employees/{id}` | employee | integration: unique employee number |
| ORG-17 | `GET /organizations/{id}/business-calendar` `PUT /organizations/{id}/business-calendar` | business_calendar, business_holiday | integration: holidays replaced whole; duplicates refused; RH only |
| ORG-08 | `POST /employees/{id}/terminate` `POST /requests/{id}/termination/cancel` `POST /requests/{id}/termination/reschedule` | employee | integration: position freed, audited; V2-078/079 an approved future departure is cancelled or moved with its reason |
| ORG-09 | `POST /requests` | employee, headcount_request | integration: outside the chain refused, two levels down allowed, and the boss shown in the request |
| ORG-10 | `POST /requests` | employee, headcount_request, vacancy | integration: inherited position and date |
| ORG-11 | `POST /employees` `PATCH /employees/{id}` | employee, position | integration: second holder rejected |
| ORG-12 | `POST /employees/import` | employee | integration: bad header refuses the file |
| ORG-13 | `GET /employees/{id}` | employee, audit_log | integration: history listed |
| ORG-14 | `GET /org-chart` | org_unit, position, employee | integration: same node count in the three modes; e2e: mode switch keeps the selection |
| ORG-15 | `GET /org-chart` `GET /positions` | org_unit, position, employee | integration: scoped descendants; e2e: the highlighted chain is the walk over `parentPositionId`, and a unit click scopes to its subtree with the keyboard alone |
| ORG-16 | `GET /org-chart` | org_unit, position | e2e: first click reveals one level and the hidden count matches |

### TPL — Catalogs

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| TPL-01 | `POST /job-templates` `GET /job-templates/{id}` | job_template | integration: unique name per tenant |
| TPL-02 | `POST /job-templates` `PATCH /job-templates/{id}` | job_template_responsibility | integration: order persists |
| TPL-03 | `POST /job-templates` | job_template | unit: max below min rejected |
| TPL-04 | `POST /job-templates` | job_template, position | integration: reporting title returned |
| TPL-05 | `POST /job-templates` | job_template_skill | integration: required flag |
| TPL-06 | `GET /job-templates` `PATCH /job-templates/{id}` | job_template | integration: version increments |
| TPL-07 | `GET /publication-channels` `POST /publication-channels` `PATCH /publication-channels/{id}` | publication_channel | integration: four seeded, one custom |
| TPL-08 | `GET /publication-templates` `POST /publication-templates` `PATCH /publication-templates/{id}` | publication_template | integration: limit enforced |
| TPL-09 | `POST /vacancies/{id}/publications` | publication_record | unit: unknown placeholder fails the render |
| TPL-10 | `GET /document-types` `POST /document-types` | document_type | integration: six seeded |
| TPL-11 | `PUT /job-templates/{id}/documents` | job_template_document | integration: duplicate type rejected |
| TPL-12 | `POST /job-templates/{id}/clone` | job_template | integration: independent copy |

### REQ — Headcount request

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| REQ-01 | `GET /requests` `GET /requests/summary` `POST /requests` | headcount_request | integration: draft created |
| REQ-02 | `POST /requests` | headcount_request, employee | integration: replacement needs a termination |
| REQ-03 | `POST /requests` | headcount_request | unit: 39-character justification rejected |
| REQ-04 | `POST /requests/{id}/submit` `DELETE /requests/{id}/schedule` | headcount_request | integration: fields frozen; V2-047 schedule in the future and cancel before sending |
| REQ-05 | `POST /requests/{id}/decision` `GET /request-approvers` `GET /request-approvers/accounts` `POST /request-approvers` `PATCH /request-approvers/{id}` `DELETE /request-approvers/{id}` | request_approval, request_approver | integration: level order enforced, fixed approvers and automatic level |
| REQ-06 | `POST /requests/{id}/decision` | request_approval | integration: new round on resubmit |
| REQ-07 | `POST /requests/{id}/cancel` | headcount_request | integration: a request that became a vacancy cannot be cancelled, and only the requester or an administrator may withdraw it |
| REQ-08 | `GET /requests/{id}` | request_approval | integration: ordered trail |
| REQ-09 | `POST /requests/{id}/vacancy` `GET /requests/{id}/assignment` `POST /requests/{id}/assignment` `GET /requests/{id}/timeline` `GET /assignments/queue` `GET /assignments/load` `GET /assignments/recruiters` | vacancy, request_assignment, process_event | integration: single conversion; V2-007 assignment, V2-008 queue/load, V2-010 timeline |

### JOB — Vacancy and publication

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| JOB-01 | `GET /vacancies` `POST /vacancies` | vacancy | integration: approved request required |
| JOB-02 | `POST /vacancies` `GET /vacancies/{id}` | vacancy | integration: snapshot unaffected by a later edit |
| JOB-03 | `POST /vacancies/{id}/channels` | vacancy_channel | integration: channel with template |
| JOB-04 | `POST /vacancies/{id}/publications` | publication_record | unit: published needs a URL |
| JOB-05 | `POST /vacancies/{id}/pause` `POST /vacancies/{id}/close` | vacancy | integration: close with active applications refused |
| JOB-06 | `PATCH /vacancies/{id}` | vacancy | integration: visibility flag |
| JOB-07 | `GET /reports/sources` `GET /vacancies/{id}/pipeline` | application | integration: sum equals pipeline total |
| JOB-08 | `POST /vacancies` | vacancy, job_template | integration: missing template rejected |

### CVS — Intake

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| CVS-01 | `GET /intakes` `POST /intake-mailbox/sync` | intake | integration: IMAP stub creates one intake |
| CVS-02 | `POST /intakes/upload` | intake, stored_file | integration: DOCX accepted |
| CVS-03 | POST /intakes/upload — deduplication | stored_file | integration: same hash, one file |
| CVS-04 | `POST /intakes/{id}/route` | intake, vacancy | integration: alias and manual routing |
| CVS-05 | internal — storage contract | stored_file | contract: local and S3 adapters |
| CVS-06 | `POST /intakes/upload` | intake | unit: renamed executable rejected |
| CVS-07 | `GET /intakes` `POST /intakes/{id}/reject` | intake | integration: oldest first, unrouted only |
| CVS-08 | `GET /intakes` | intake | integration: metadata persisted |

### CAN — Candidate

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| CAN-01 | `POST /candidates` | candidate, intake | integration: intake linked |
| CAN-02 | `GET /search` `GET /candidates` `POST /candidates` `PATCH /candidates/{id}` `GET /candidates/{id}/record` `GET /candidates/{id}/photo` `PUT /candidates/{id}/photo` `POST /candidates/{id}/documents` `GET /candidates/{id}/documents` `POST /candidates/{id}/documents/{documentId}/review` `POST /candidates/{id}/portal-access` `GET /portal/record` `GET /portal/progress` `GET /portal/contract` `PUT /portal/record` `GET /portal/photo` `PUT /portal/photo` `GET /portal/documents` `POST /portal/documents` `GET /health/questionnaires` `GET /health/questionnaires/{id}` `POST /health/questionnaires` `POST /health/questionnaires/{id}/publish` `POST /health/questionnaires/{id}/retire` `POST /health/questionnaires/{id}/questions` `PATCH /health/questions/{id}` `POST /health/questions/{id}/options` `PATCH /health/options/{id}` `GET /health/rules` `POST /health/rules` `PATCH /health/rules/{id}` `GET /health/rules/preview` `POST /health/questions/{id}/conditions` `DELETE /health/conditions/{id}` `POST /health/questionnaires/{id}/resolve` `GET /portal/health` `PUT /portal/health` `GET /candidates/{id}/health` `GET /health/procedures` `GET /health/procedures/{id}` `PATCH /health/procedures/{id}` `POST /health/procedures/{id}/attend` `GET /health/access-log` `GET /health/dashboard` `GET /health/export` | candidate, vacancy, position, org_unit, employee, headcount_request, candidate_profile, candidate_portal_identity, candidate_document, stored_file, health_questionnaire, health_question, health_option, health_answer, health_condition, health_rule, health_procedure, health_procedure_log, health_access_log | integration: unique email per tenant; the portal record, photo, documents and progress are scoped to their token; review and access are RH/Admin; the health editor is RH/Admin; a submitted answer opens the procedure that RH attends once; each health read leaves an append-only access row and only RH/Admin read it; the dashboard matches the answers and the procedures; the export repeats them and leaves audit; V2-063 shows the finalist state in the portal record; the global search is accent-insensitive, returns at most five rows per family and nothing below two characters |
| CAN-03 | `POST /candidates/{id}/merge` | candidate, application | integration: applications moved |
| CAN-04 | `POST /candidates` | candidate_consent | unit: missing consent rejected |
| CAN-05 | `POST /candidates/{id}/erase` | candidate, stored_file | integration: anonymized, files deleted |
| CAN-06 | internal — sweep job | candidate | integration: dry run and sweep |
| CAN-07 | `PATCH /candidates/{id}` | candidate | integration: blocked candidate skipped |
| CAN-08 | `GET /candidates/{id}` | candidate_event | integration: chronological timeline |
| CAN-09 | `POST /portal/auth` `GET /portal/session` | candidate_portal_identity | integration: portal token and internal token reject each other; five failures lock the access |

### SCR — Questionnaire and screening

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| SCR-01 | `POST /questionnaires` `GET /questionnaires` `GET /questionnaires/{id}` | questionnaire | integration: one active general |
| SCR-02 | `PATCH /questionnaires/{id}` | questionnaire_question | unit: required unanswered blocks |
| SCR-03 | `PATCH /questionnaires/{id}` | questionnaire_condition | unit: false condition hides and discards |
| SCR-04 | `POST /questionnaires` | questionnaire, job_template | integration: job questionnaire per template |
| SCR-05 | `PUT /vacancies/{id}/questionnaires` `GET /vacancies/{id}/questionnaires` | vacancy_questionnaire | integration: merged ordered list |
| SCR-06 | `POST /applications/{id}/screen` | screening_decision | integration: answers stored with version |
| SCR-07 | `POST /applications/{id}/screen` | screening_decision, application | unit: knockout fails, red flag does not |
| SCR-08 | `PATCH /questionnaires/{id}` | questionnaire | integration: version created on edit |
| SCR-09 | `POST /applications/{id}/reject` `POST /applications/{id}/move` | screening_decision, stage_transition | unit: reason required |
| SCR-10 | `POST /applications/{id}/screen` | screening_decision | integration: summary and notes |
| SCR-11 | `POST /applications/{id}/reject` `POST /applications/reject` | stage_transition | integration: partial failure does not roll back |
| SCR-12 | `GET /notification-templates` | notification_template | integration: fallback per stage |
| SCR-13 | `POST /applications/{id}/reopen` | stage_transition | integration: previous stage restored |

### PIP — Pipeline

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| PIP-01 | `GET /pipeline-stages` `PATCH /pipeline-stages/{id}` | pipeline_stage | integration: eight seeded |
| PIP-02 | `POST /applications/{id}/move` | application, stage_transition | integration: transition row appended |
| PIP-03 | `POST /applications/{id}/move` | pipeline_stage | unit: illegal transition rejected |
| PIP-04 | `PATCH /pipeline-stages/{id}` | pipeline_stage | unit: business-day calculation |
| PIP-05 | `GET /vacancies/{id}/pipeline` | application | integration: flag matches report |
| PIP-06 | `GET /vacancies/{id}/pipeline` | application | integration: grouped and sorted |
| PIP-07 | `POST /applications/{id}/reject` | stage_transition | unit: reason code required |
| PIP-08 | `POST /applications/{id}/contract` | application, vacancy, headcount_request | integration: one transaction, vacancy closed |

### ITV — Interviews

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| ITV-01 | `GET /applications/{id}/interviews` `POST /applications/{id}/interviews` `GET /interviewers` `GET /job-templates/{id}/interview-stages` `POST /job-templates/{id}/interview-stages` `PATCH /interview-stages/{id}` `DELETE /interview-stages/{id}` `GET /applications/{id}/interview-evaluator` `GET /interviews/{id}/proposals` `POST /interviews/{id}/proposals` `POST /interview-proposals/{id}/response` | interview, interview_panel, interview_stage, interview_proposal | integration: panel stored; V2-055 stages, V2-056 hierarchy evaluator and V2-057 date proposals |
| ITV-02 | `POST /applications/{id}/interviews` | interview_panel | unit: overlap rejected |
| ITV-03 | `POST /interviews/{id}/feedback` `GET /competencies` | interview_feedback, competency | integration: version replaces |
| ITV-04 | `POST /interviews/{id}/feedback` `GET /competencies` | interview_feedback, competency | unit: weighted mean |
| ITV-05 | `GET /interviews/{id}/ics` | interview | unit: valid calendar file |
| ITV-06 | `PATCH /interviews/{id}` `GET /interviews` `POST /interviews/{id}/result` | interview, interview_history, interview_stage, notification_log | integration: history kept; V2-059 result gates the move; V2-064 agenda keeps stage, result, panel and the day filter; V2-065 reschedules from the agenda |
| ITV-07 | `GET /vacancies/{id}/finalists` `GET /applications/{id}/finalist` `GET /applications/{id}/finalist/checklist` `POST /applications/{id}/finalist` `POST /finalists/{id}/confirm` `POST /finalists/{id}/validate` `POST /finalists/{id}/reject` | application, interview_feedback, finalist | integration: comparison payload; V2-060 finalist states, V2-061 checklist gate, V2-062 comparison state with rejection rollback and V2-066 rejection in the ficha with its bitácora |

### OFF — Offer

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| OFF-01 | `POST /applications/{id}/offer` | offer | integration: band midpoint default |
| OFF-02 | `POST /applications/{id}/offer` | offer | unit: out of band rejected; override audited |
| OFF-03 | `POST /offers/{id}/extend` | offer | unit: past expiry rejected |
| OFF-04 | `GET /applications/{id}/offer` `GET /offers/{id}` `POST /offers/{id}/response` | offer | integration: acceptance after expiry refused |
| OFF-05 | `GET /offers/{id}/letter` | offer | integration: PDF rendered from template |
| OFF-06 | internal — expiry job | offer | integration: one notification per offer |

### CTR — Contract and hiring documents

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| CTR-01 | `GET /applications/{id}/documents` | job_template_document, hiring_document | integration: required first |
| CTR-02 | `POST /applications/{id}/documents` | hiring_document, stored_file | integration: versioned upload |
| CTR-03 | `POST /applications/{id}/contract` | hiring_document, contract | unit: every missing type listed |
| CTR-04 | `POST /applications/{id}/contract` `GET /contract-templates` `POST /contract-templates` `PATCH /contract-templates/{id}` | contract, contract_template | integration: hash stored; V2-069 templates are RH data with one name each |
| CTR-05 | `GET /contracts/{id}/verify` | contract | integration: altered file detected |
| CTR-06 | `POST /applications/{id}/contract` | vacancy, headcount_request | integration: closed at zero openings |
| CTR-07 | `POST /applications/{id}/contract` `GET /contracts/{id}` `GET /applications/{id}/signing-appointments` `POST /applications/{id}/signing-appointments` `POST /signing-appointments/{id}/reschedule` `POST /signing-appointments/{id}/cancel` | contract, signing_appointment | unit: start before signature rejected; V2-071 appointment scheduled, moved and cancelled with history |

### NOT — Notifications

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| NOT-01 | `GET /notification-templates` `POST /notification-templates` `PATCH /notification-templates/{id}` | notification_template | integration: missing variable renders visibly |
| NOT-02 | internal - outbox events | notification_log, in_app_notification | integration: five events, one mail each; V2-067 adds proposals, reschedules and finalist proposed/validated; V2-083 writes the in-app copy for internal recipients |
| NOT-06 | `GET /in-app-notifications` `GET /in-app-notifications/unread-count` `POST /in-app-notifications/{id}/read` `POST /in-app-notifications/read-all` `GET /notification-events` `PATCH /notification-events/{key}` | in_app_notification, notification_event | integration: notices are read by their owner; the catalogue decides channels; retention removes only read/delivered |
| NOT-03 | `GET /settings` `PATCH /settings` `POST /settings/smtp/test` | tenant_setting | integration: test send reports the SMTP code |
| NOT-04 | `GET /notifications/log` | notification_log | integration: status filter |
| NOT-05 | `POST /notifications/{id}/retry` | notification_log | unit: capped at three |

### AGY - Agency

| ID | Endpoints | Tables | Tests |
| :--- | :--- | :--- | :--- |
| AGY-01 | `GET /client-submissions` `GET /applications/{id}/client-submissions` `POST /applications/{id}/client-submissions` `POST /client-submissions/{id}/accept` `POST /client-submissions/{id}/reject` `POST /client-submissions/{id}/withdraw` | client_submission | integration: one active send; the client answers; a rejection needs its reason; the agency withdraws |

| AGY-02 | `GET /placements` `GET /applications/{id}/placement` `GET /organizations/{id}/client-profile` `PUT /organizations/{id}/client-profile` `GET /reports/clients` `GET /reports/clients/export` `POST /organizations/{id}/client-users` | placement, client_profile | integration: one placement per application; the client reads its own; the percentage is validated; the report and its export repeat the rows; the client account is born with its membership |
| AGY-03 | `GET /placements` `PATCH /placements/{id}/fee` | placement | integration: the amount keeps its percentage and the status moves between pending and paid |

### RPT - Reports

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| RPT-01 | `GET /reports/funnel` | application, stage_transition | integration: counts per stage |
| RPT-02 | `GET /reports/time-to-fill` | headcount_request, contract | unit: business-day subtraction |
| RPT-03 | `GET /reports/cost-per-hire` | publication_record, contract | unit: zero-cost hires explicit |
| RPT-04 | `GET /reports/sources` | application | integration: totals reconcile |
| RPT-05 | `GET /reports/sla` `GET /reports/time-metrics` `GET /reports/time-metrics/export` | application, pipeline_stage | integration: median and share; V2-093 response, aging, stage and time to fill with the calendar; V2-098 the XLSX repeats the same figures |
| RPT-06 | `GET /reports/rejections` | stage_transition | integration: sums to rejected total |
| RPT-07 | `GET /reports/terminations` | employee | integration: sums to roster transitions |

### SYS — System

| Requirement | Endpoints | Tables | Test |
| :--- | :--- | :--- | :--- |
| SYS-01 | `GET /health/live` `GET /health/ready` | — | integration: readiness 503 with the database stopped |
| SYS-02 | internal — backup job | — | ops: dump present in the destination |
| SYS-03 | internal — restore rehearsal | — | ops: timed rehearsal logged |
| SYS-04 | internal — migration on start | — | integration: pending and ahead schemas |
| SYS-05 | internal — rollback procedure | — | ops: timed rollback |
| SYS-06 | internal — installer | — | ops: clean host install |
| SYS-07 | `POST /license/activate` | license | integration: egress blocked |
| SYS-08 | `POST /exports` | candidate, application, contract | integration: manifest counts match |

---

## 2. Non-functional requirements

| Group | Verification | Where |
| :--- | :--- | :--- |
| NFR-1 | k6 load profiles, seeded fixtures, Lighthouse | [`NFR.md`](NFR.md) section NFR-1 |
| NFR-2 | Seeded fixtures at target capacity, pool test | [`NFR.md`](NFR.md) section NFR-2 |
| NFR-3 | Timed restore rehearsal, SMTP-down run, monthly probe log | [`OPERATIONS.md`](OPERATIONS.md) |
| NFR-4 | Security test suite: isolation, rotation, sniffing, trigger | [`SECURITY.md`](SECURITY.md) |
| NFR-5 | Consent non-null, sweep dry run, erasure test, log scan | [`SPEC.md`](SPEC.md) rules RN-32 to RN-36 |
| NFR-6 | Timed install, timed update, log parse, egress-blocked start | [`OPERATIONS.md`](OPERATIONS.md) |
| NFR-7 | axe-core per screen, keyboard walkthrough, timed flows | [`UI.md`](UI.md) section 11 |
| NFR-8 | Coverage report, contract tests, dependency review, architecture tests | [`SPEC.md`](SPEC.md) section 4 |

---

## 3. Orphans, forward

Requirements with no endpoint, and why that is correct.

| Requirement | Reason it has no endpoint |
| :--- | :--- |
| TEN-04 | Row-level security is enforced by the database, not by a route |
| TEN-07 | Tenant provisioning is a command executed by the operator, not an operation of the tenant's API |
| IAM-05 | Enforcement is cross-cutting; its test is an inventory over every route |
| IAM-09 | The second factor is a step inside `POST /auth/login` and, for the directory, the challenge that `POST /auth/oidc/exchange` returns before the session |
| AUD-01 | Written inside the transaction that performs the action |
| AUD-03 | A database trigger, not an endpoint |
| CVS-05 | An adapter contract, verified by the two storage implementations |
| CAN-06 | A scheduled job |
| CAN-09 | An absence verified by the route inventory |
| OFF-06 | A scheduled job |
| NOT-02 | Triggered by domain events, sent by the worker |
| SYS-02 | A scheduled job |
| SYS-03 | A procedure, logged |
| SYS-04 | Executed at service start |
| SYS-05 | A procedure, logged |
| SYS-06 | An installer |

Every other requirement has at least one endpoint.

## 4. Orphans, backward

| Check | Result |
| :--- | :--- |
| Endpoints in the contract with no requirement | None. Every one of the 118 operations appears in section 1 |
| Tables in the schema with no requirement | None. Every one of the 44 tables is referenced by at least one requirement row |
| Business rules with no requirement | None. Rules RN-01 to RN-60 support a requirement row above, except RN-57 to RN-60 which support SYS-04, SYS-07 and NFR-3.4 |
| Tasks with no requirement | Verified by `check-tasks.py`; a task tracing nothing fails the gate |

The claim of zero backward orphans is checked, not asserted: `check-traceability.py` compares the contract against this file and reports any operation that appears here and not there, or there and not here.
