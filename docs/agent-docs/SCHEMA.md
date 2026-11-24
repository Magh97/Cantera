# SCHEMA

44 tables. Every one carries `tenant_id` and an RLS policy except `tenant`.

## Conventions
| Item | Rule |
|------|------|
| PK | `uuid`, UUIDv7, generated in the app |
| Tenant | `tenant_id uuid not null`, part of composite keys |
| Money | `numeric(19,4)`, currency on `tenant` |
| Time | `timestamptz` UTC; `date` for signature, start, termination |
| Text | `text` with a `length()` check; no `varchar(n)` |
| Soft delete | `active boolean` on catalogs only |
| Business delete | Never; state changes |

## Tenant and identity (8)
`tenant`, `tenant_setting`, `license`, `user_account`, `role`, `user_role`, `refresh_token`, `audit_log`

## Organization (3)
`org_unit` (parent_id), `position` (parent_position_id, single_headcount), `employee` (employee_number, position_id, unit_id, manager_id, status, termination_type, termination_date)

## Catalogs (7)
`job_template` (band, version, position_id, snapshot source), `job_template_responsibility`, `job_template_skill`, `publication_channel`, `publication_template` (limit, body), `document_type`, `job_template_document` (required)

## Request and vacancy (5)
`headcount_request` (kind, replaces_employee_id, on_behalf_of_employee_id, status, approval_round), `request_approval` (round, level, decision), `vacancy` (template_snapshot jsonb, openings, status), `vacancy_channel`, `publication_record`

## Intake and candidate (5)
`intake` (message_id, status unrouted|routed|rejected|duplicate), `stored_file` (sha256 unique per tenant), `candidate`, `candidate_consent`, `candidate_event`

## Questionnaire and pipeline (11)
`questionnaire` (scope general|job, version), `questionnaire_question` (kind, knockout, red_flag, options), `questionnaire_condition` (depends_on, operator), `vacancy_questionnaire`, `screening_decision` (answers jsonb, result), `pipeline_stage`, `application` (current_stage_id, source_channel_id), `stage_transition`, `interview`, `interview_panel`, `interview_feedback` (version, weighted_score)

## Closing (5)
`offer` (band_override_reason, status), `contract` (content_hash, signer_name, signature_date), `hiring_document` (version), `notification_template`, `notification_log`

## Critical constraints
| Constraint | Effect |
|------------|--------|
| `unique (tenant_id, sha256)` on `stored_file` | Deduplication |
| `unique (vacancy_id, candidate_id)` on `application` | One application per pair |
| `unique (application_id)` on `contract` | One contract |
| check on `headcount_request` | Replacement needs `replaces_employee_id` |
| check on `employee` | `terminated` iff type and date present |
| check on `contract` | `start_date >= signature_date` |
| policy on every tenant table | Isolation |

## Indexes that matter
| Index | Query |
|-------|-------|
| `application (tenant_id, vacancy_id, current_stage_id, current_since)` | Pipeline and overdue |
| `intake (tenant_id, status, received_at)` | Intake queue |
| `candidate (tenant_id, last_activity_at) where anonymized_at is null` | Retention sweep |
| `audit_log (tenant_id, entity, entity_id)` | One record's trail |
| `employee (tenant_id, position_id) where status='active'` | Position holder |

Full DDL: `docs/SCHEMA.md`.
