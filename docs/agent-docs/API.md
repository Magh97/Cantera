# API

118 operations. Contract: `docs/api/openapi.yaml`. This file is the map, the contract is the truth.

## Envelope
```
error: { code, message, field?, correlationId }
list:  { items, total, page, size }   page size max 200
```
Status from family: 401 auth, 403 authorization, 404 not found, 409 state, 422 validation, 400 licence.

## Groups
| Group | Count | Notes |
|-------|-------|-------|
| Auth | 4 | login, refresh, logout, me |
| Users | 7 | includes roles and reset |
| Settings | 4 | settings, licence |
| Audit | 2 | query, one entry |
| Organization | 13 | units, positions, employees, import, terminate, chart |
| Catalogs | 14 | job templates, channels, publication templates, document types |
| Requests | 7 | create, submit, decision, cancel, convert |
| Vacancies | 13 | create, channels, publications, pause, close, pipeline, questionnaires, finalists, stages |
| Intake | 5 | list, upload, route, reject, mailbox sync |
| Candidates | 6 | search, create, detail, patch, merge, erase |
| Questionnaires | 7 | create, detail, questions, condition, delete |
| Applications | 5 | detail, screen, move, reject, reopen |
| Interviews | 5 | list, create, patch, feedback, ics |
| Offers | 5 | create, get, extend, response, letter |
| Contracts | 5 | documents list/upload, register, get, verify |
| Notifications | 5 | templates, log, retry |
| Reports | 7 | funnel, time-to-fill, cost, sources, sla, rejections, terminations |
| Health | 3 | live, ready, version |
| Exports | 1 | data export |

## Rules
| Rule | Detail |
|------|--------|
| Version prefix | `/api/v1`; breaking change creates `/api/v2` |
| Tenancy | From the session; a tenant id in body or query is ignored |
| Concurrency | `If-Match` with `version`; stale returns `CONFLICT` |
| Idempotency | `Idempotency-Key` on retryable mutations |
| Files | `multipart/form-data`, 15 MB, content-sniffed |
| No realtime | No websocket, no SSE |
| Public routes | login, refresh, health, ICS download |

## Error codes to know
`INVALID_CREDENTIALS` `ACCOUNT_LOCKED` `TOKEN_REUSED` `FORBIDDEN` `NOT_IN_REPORTING_CHAIN`
`REQUEST_INCOMPLETE` `APPROVAL_OUT_OF_ORDER` `REQUEST_STATE_INVALID` `REQUEST_ALREADY_CONVERTED`
`VACANCY_TEMPLATE_REQUIRED` `VACANCY_STATE_INVALID` `PUBLICATION_TOO_LONG` `TEMPLATE_PLACEHOLDER_UNKNOWN`
`FILE_REJECTED` `CONSENT_REQUIRED` `CANDIDATE_BLOCKED` `POSITION_OCCUPIED` `EMPLOYEE_NUMBER_TAKEN` `CHART_TOO_LARGE`
`QUESTION_CONDITION_INVALID` `QUESTION_ANSWER_REQUIRED` `STAGE_TRANSITION_INVALID` `REJECTION_REASON_REQUIRED`
`INTERVIEW_CONFLICT` `OFFER_OUT_OF_BAND` `OFFER_EXPIRED` `HIRING_DOCUMENTS_MISSING` `CONTRACT_TAMPERED`
`LICENSE_INVALID` `SCHEMA_AHEAD` `CONFLICT` `VALIDATION_FAILED` `NOT_FOUND`
