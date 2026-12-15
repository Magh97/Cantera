# Data model

Seventy-nine tables in one schema, every one carrying `tenant_id` and a row-level security policy from the first migration. UUIDv7 identifiers, `numeric(19,4)` for money, `timestamptz` for every instant.

**Related:** [`ARCHITECTURE.md`](ARCHITECTURE.md) · [`API.md`](API.md) · [`SPEC.md`](SPEC.md) · ADR [`0002`](adr/0002-tenancy-single-schema-rls.md), [`0007`](adr/0007-uuidv7-money-and-time.md)

---

## 1. Conceptual model

Six clusters, each owning its tables:

```mermaid
flowchart LR
    TENANT["TENANT"] --> IAM["IAM"]
    TENANT --> AUD["AUD"]
    TENANT --> SYS["SYS"]
    IAM --> ORG["ORG"]
    ORG --> TPL["TPL"]
    TPL --> REQ["REQ"]
    REQ --> JOB["JOB"]
    JOB --> CVS["CVS"]
    JOB --> PIP["PIP"]
    CVS --> CAN["CAN"]
    PIP --> SCR["SCR"]
    SCR --> CAN
    PIP --> ITV["ITV"]
    ITV --> OFF["OFF"]
    OFF --> CTR["CTR"]
    CAN --> CTR
    IAM --> NOT["NOT"]
    IAM --> RPT["RPT<br/>vistas"]
```

| Cluster | Tables | Notes |
| :--- | :--- | :--- |
| Tenant and identity | 14 | `tenant`, `tenant_setting`, `tenant_host`, `oidc_login`, `organization`, `organization_membership`, `user_invitation`, `license`, `user_account`, `role`, `user_role`, `refresh_token`, `audit_log`, `process_event` |
| Organization and catalogs | 12 | `org_unit`, `position`, `employee`, `business_calendar`, `business_holiday`, `job_template`, `job_template_responsibility`, `job_template_skill`, `publication_channel`, `publication_template`, `document_type`, `job_template_document` |
| Request and vacancy | 7 | `headcount_request`, `request_approval`, `request_approver`, `request_assignment`, `vacancy`, `vacancy_channel`, `publication_record` |
| Intake and candidate | 9 | `intake`, `stored_file`, `candidate`, `candidate_profile`, `candidate_portal_identity`, `candidate_document`, `candidate_consent`, `candidate_event`, `finalist` |
| Questionnaire and pipeline | 13 | `questionnaire`, `questionnaire_question`, `questionnaire_condition`, `vacancy_questionnaire`, `screening_decision`, `pipeline_stage`, `application`, `stage_transition`, `interview_stage`, `interview`, `interview_panel`, `interview_feedback`, `interview_proposal` |
| Health | 9 | `health_questionnaire`, `health_question`, `health_option`, `health_answer`, `health_condition`, `health_rule`, `health_procedure`, `health_procedure_log`, `health_access_log` |
| Closing and messaging | 12 | `offer`, `contract`, `contract_template`, `signing_appointment`, `hiring_document`, `client_submission`, `placement`, `client_profile`, `notification_template`, `notification_log`, `in_app_notification`, `notification_event` |

### 1.1 Núcleo de contratación

The path from the organization to the signed contract. Every relation is a foreign key with the
tenant column beside it; `finalist` and `offer` are optional because not every application reaches
them.

```mermaid
erDiagram
    TENANT ||--o{ ORGANIZATION : agrupa
    ORGANIZATION ||--o{ ORG_UNIT : contiene
    ORG_UNIT ||--o{ POSITION : define
    POSITION ||--o{ EMPLOYEE : ocupa
    ORG_UNIT ||--o{ HEADCOUNT_REQUEST : solicita
    JOB_TEMPLATE ||--o{ HEADCOUNT_REQUEST : describe
    HEADCOUNT_REQUEST ||--o| VACANCY : abre
    VACANCY ||--o{ APPLICATION : recibe
    CANDIDATE ||--o{ APPLICATION : postula
    PIPELINE_STAGE ||--o{ APPLICATION : etapa
    APPLICATION ||--o{ INTERVIEW : agenda
    APPLICATION ||--o| FINALIST : finaliza
    APPLICATION ||--o| OFFER : ofrece
    APPLICATION ||--o| CONTRACT : firma
```

### 1.2 Contrato, cita y calendario

The signed contract closes the application; a temporary contract keeps its end date and a business
calendar gives the working days to every SLA.

```mermaid
erDiagram
    APPLICATION ||--o| SIGNING_APPOINTMENT : cita
    CONTRACT_TEMPLATE ||--o{ CONTRACT : plantilla
    APPLICATION ||--o| CONTRACT : firma
    ORGANIZATION ||--o| BUSINESS_CALENDAR : calendario
    BUSINESS_CALENDAR ||--o{ BUSINESS_HOLIDAY : feriados
    CONTRACT ||--o| PLACEMENT : coloca
```

### 1.3 Agencia

The agency sends a candidate to a client; an accepted submission becomes a placement with its fee.
A client account belongs to one organization and sees only its rows through the membership.

```mermaid
erDiagram
    ORGANIZATION ||--o{ CLIENT_SUBMISSION : recibe
    APPLICATION ||--o{ CLIENT_SUBMISSION : propone
    CLIENT_SUBMISSION ||--o| PLACEMENT : coloca
    ORGANIZATION ||--o| CLIENT_PROFILE : configura
    ORGANIZATION ||--o{ PLACEMENT : hospeda
    PLACEMENT ||--|| APPLICATION : una_por
```

### 1.4 Mensajería

```mermaid
erDiagram
    TENANT ||--o{ NOTIFICATION_TEMPLATE : plantillas
    TENANT ||--o{ NOTIFICATION_LOG : correos
    TENANT ||--o{ IN_APP_NOTIFICATION : avisos
    TENANT ||--o{ NOTIFICATION_EVENT : canales
```

---

## 2. Conventions

| Convention | Rule |
| :--- | :--- |
| Identifier | `uuid` generated in the application as UUIDv7. Time-ordered, index-friendly, no sequence contention |
| Tenant column | `tenant_id uuid not null` on every table except `tenant`; part of the primary key of join tables |
| Money | `numeric(19,4)`; the currency lives on `tenant.currency` and is never stored per row |
| Time | `timestamptz`, always UTC. Presentation uses `tenant.timezone`. Business-day arithmetic uses a calendar per tenant |
| Text | `text` with `check (length(...) <= n)`; no `varchar(n)` |
| Soft delete | Only `active boolean` on catalogs and users. Business records are never deleted, they change state |
| Audit | Trigger-based `audit_log` insert from the application layer, not a database trigger on every table: the entry needs the actor and the reason. The append-only triggers refuse update, delete and truncate for the application role; only the table owner connection used by the platform tenant-deletion command and the development reset can delete (S-10) |
| Isolation | `alter table ... enable row level security` plus one policy per table: `using (tenant_id = current_setting('app.tenant_id')::uuid)` |

The isolation pattern, applied identically to every tenant table:

```sql
create policy tenant_isolation on candidate
  using (tenant_id = current_setting('app.tenant_id')::uuid)
  with check (tenant_id = current_setting('app.tenant_id')::uuid);
```

`app.tenant_id` is set with `set local` inside the request transaction and reset on release. A connection returned to the pool without a tenant reads zero rows rather than everything.

---

## 3. Physical schema

```sql
-- ============================================================ Tenant
create table tenant (
  id            uuid primary key,
  slug          text not null unique check (slug ~ '^[a-z0-9-]{3,40}$'),
  legal_name    text not null,
  rfc           text,
  address       text,
  phone         text,
  timezone      text not null default 'America/Mexico_City',
  currency      char(3) not null default 'MXN',
  logo_key      text,
  active        boolean not null default true,
  created_at    timestamptz not null default now()
);

create table tenant_setting (
  tenant_id             uuid primary key references tenant(id),
  offer_validity_days   smallint not null default 5,
  retention_months      smallint not null default 24,
  sla_business_days     smallint not null default 5,
  approval_levels       smallint not null default 2 check (approval_levels between 1 and 2),
  mailbox_host          text,
  mailbox_port          integer,
  mailbox_user          text,
  mailbox_secret_enc    bytea,
  smtp_host             text,
  smtp_port             integer,
  smtp_user             text,
  smtp_secret_enc       bytea,
  smtp_sender           text,
  smtp_reply_to         text,
  storage_quota_bytes   bigint not null default 10737418240,
  offer_letter_template text,
  oidc_issuer           text,
  oidc_client_id        text,
  oidc_secret_enc       bytea
);

-- V2. The business entity that owns vacancies and people; an internal organization and, in
-- agency mode, one per client. The parent link nests legal entities inside a group.
create table organization (
  id                     uuid primary key,
  tenant_id              uuid not null references tenant(id),
  code                   text not null,
  name                   text not null,
  legal_name             text not null,
  rfc                    text,
  kind                   text not null check (kind in ('internal', 'client')),
  parent_organization_id uuid references organization(id),
  active                 boolean not null default true,
  created_at             timestamptz not null default now(),
  unique (tenant_id, code),
  check (parent_organization_id is null or parent_organization_id <> id)
);

-- V2-091. The working calendar of an organization; Saturday and Sunday are fixed and the holidays
-- are added by RH.
create table business_calendar (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  organization_id uuid not null unique references organization(id) on delete cascade,
  created_at      timestamptz not null,
  updated_at      timestamptz not null
);

create table business_holiday (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  calendar_id uuid not null references business_calendar(id) on delete cascade,
  date        date not null,
  name        text not null,
  unique (calendar_id, date)
);

-- V2. The organization scope of a user: one row per role. An agency recruiter can belong to
-- several clients; a client user normally has one organization.
create table organization_membership (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  organization_id uuid not null references organization(id),
  user_id         uuid not null references user_account(id),
  role_id         uuid not null references role(id),
  active          boolean not null default true,
  created_at      timestamptz not null default now(),
  unique (organization_id, user_id, role_id)
);

-- V2. A pending invitation: the email, the organization, the role and the unit it grants, and
-- a hashed one-time token. The account exists without a password until the invitation is accepted.
create table user_invitation (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  organization_id uuid not null references organization(id),
  role_id         uuid not null references role(id),
  unit_id         uuid references org_unit(id),
  email           text not null,
  token_hash      text not null unique,
  expires_at      timestamptz not null,
  accepted_at     timestamptz,
  created_at      timestamptz not null default now()
);

create table license (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  license_key   text not null,
  seats         integer not null,
  issued_at     date not null,
  expires_at    date,
  signature     bytea not null,
  activated_at  timestamptz,
  unique (tenant_id)
);

-- TEN-07. One hostname per row; the resolver reads it before a session exists, through the
-- host_lookup policy that matches only the host set for that transaction.
create table tenant_host (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  host        text not null,
  created_at  timestamptz not null default now(),
  unique (host),
  check (host = lower(host) and host <> '')
);

-- IAM-08. One directory trip: the state is the primary key, the verifier and nonce belong to that
-- attempt, and the ticket is the one-time hand-off exchanged for a session.
create table oidc_login (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  code_verifier   text not null,
  nonce           text not null,
  redirect_uri    text not null,
  created_at      timestamptz not null,
  expires_at      timestamptz not null,
  callback_at     timestamptz,
  user_id         uuid,
  ticket          text unique,
  consumed_at     timestamptz
);

-- ============================================================ Identity
create table user_account (
  id                  uuid primary key,
  tenant_id           uuid not null references tenant(id),
  email               text not null,
  full_name           text not null,
  password_hash       text,
  external_subject    text,
  mfa_secret_enc      bytea,
  mfa_last_step       bigint,
  mfa_challenge_id    uuid,
  failed_attempts     smallint not null default 0,
  locked_until        timestamptz,
  must_change_password boolean not null default false,
  active              boolean not null default true,
  created_at          timestamptz not null default now()
);
create unique index user_account_email_uq on user_account (tenant_id, lower(email));

create table role (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  key         text not null,
  name        text not null,
  fixed       boolean not null default true,
  unique (tenant_id, key)
);

create table user_role (
  tenant_id   uuid not null references tenant(id),
  user_id     uuid not null references user_account(id),
  role_id     uuid not null references role(id),
  primary key (user_id, role_id)
);

create table refresh_token (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  user_id       uuid not null references user_account(id),
  token_hash    text not null unique,
  family_id     uuid not null,
  issued_at     timestamptz not null default now(),
  expires_at    timestamptz not null,
  rotated_at    timestamptz,
  revoked_at    timestamptz
);

-- G3. A destructive administrator action waits for a second administrator. One pending request
-- per action and target; the request and the decision are audited.
create table admin_approval (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  action          varchar(40) not null,
  target_id       uuid not null,
  reason          text,
  requested_by    uuid not null references user_account(id),
  requested_at    timestamptz not null,
  status          varchar(20) not null default 'pending',
  decided_by      uuid references user_account(id),
  decided_at      timestamptz,
  decision_reason text,
  check (action in ('user.deactivate', 'candidate.erase')),
  check (status in ('pending', 'approved', 'rejected'))
);
create index admin_approval_pending_ix
  on admin_approval (tenant_id, status, requested_at);
create unique index admin_approval_pending_uq
  on admin_approval (tenant_id, action, target_id)
  where status = 'pending';

create table audit_log (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  actor_id      uuid,
  actor_role    text,
  entity        text not null,
  entity_id     uuid,
  action        text not null,
  before        jsonb,
  after         jsonb,
  reason        text,
  ip            inet,
  correlation_id uuid not null,
  occurred_at   timestamptz not null default now()
);

-- V2-010. The normalized timeline for metrics. Append-only like the audit log, but it carries the
-- facts a screen reads (recruiter, reason, counts) instead of a before/after of the whole row.
create table process_event (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  organization_id uuid references organization(id),
  entity          text not null,
  entity_id       uuid not null,
  action          text not null,
  actor_id        uuid,
  actor_role      text,
  data            jsonb,
  correlation_id  uuid not null,
  occurred_at     timestamptz not null
);

create index process_event_timeline_ix
on process_event (tenant_id, entity, entity_id, occurred_at);

-- ============================================================ Organization
create table org_unit (
  id                  uuid primary key,
  tenant_id           uuid not null references tenant(id),
  organization_id     uuid references organization(id),
  code                text not null,
  name                text not null,
  kind                text not null default 'department' check (kind in ('direction', 'management', 'department', 'area')),
  manager_employee_id uuid references employee(id),
  parent_id           uuid references org_unit(id),
  active              boolean not null default true,
  unique (tenant_id, code)
);

create table position (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  unit_id       uuid not null references org_unit(id),
  code          text not null,
  title         text not null,
  parent_position_id uuid references position(id),
  single_headcount boolean not null default true,
  active        boolean not null default true,
  unique (tenant_id, code)
);

create table employee (
  id                uuid primary key,
  tenant_id         uuid not null references tenant(id),
  employee_number   text not null,
  full_name         text not null,
  work_email        text,
  position_id       uuid not null references position(id),
  unit_id           uuid not null references org_unit(id),
  manager_id        uuid references employee(id),
  hire_date         date not null,
  status            text not null default 'active' check (status in ('active','terminated')),
  termination_type  text check (termination_type in ('voluntary','involuntary')),
  termination_date  date,
  termination_reason text,
  scheduled_termination_date date,
  scheduled_termination_type text check (scheduled_termination_type in ('voluntary','involuntary')),
  scheduled_termination_reason text,
  created_at        timestamptz not null default now(),
  unique (tenant_id, employee_number),
  check ((status = 'terminated') = (termination_type is not null and termination_date is not null)),
  check (termination_date is null or termination_date >= hire_date),
  check (scheduled_termination_date is null or scheduled_termination_date >= hire_date)
);
create index employee_active_by_position
  on employee (tenant_id, position_id) where status = 'active';
create index employee_manager
  on employee (tenant_id, manager_id);
-- The work email is how an account is recognized as a person: an approval and the on-behalf rule
-- both compare it. Two employees sharing one would be two people the product cannot tell apart.
create unique index employee_work_email
  on employee (tenant_id, work_email) where work_email is not null;
-- ORG-11. The use case counts holders before assigning, and two assignees arriving together both
-- read zero. The trigger locks the chair, counts again and refuses the second one; the use case
-- still answers first, with a sentence the screen can show.
create function employee_single_headcount_guard() returns trigger
language plpgsql as $$
declare
  single boolean;
  holders integer;
begin
  if new.status <> 'active' then
    return new;
  end if;

  select p.single_headcount into single
    from position p
   where p.id = new.position_id
     for update;

  if single is not true then
    return new;
  end if;

  select count(*) into holders
    from employee e
   where e.tenant_id = new.tenant_id
     and e.position_id = new.position_id
     and e.status = 'active'
     and e.id <> new.id;

  if holders > 0 then
    raise exception 'The position already has an active holder; it is a single-headcount chair.'
      using errcode = 'check_violation',
            constraint = 'employee_single_headcount';
  end if;

  return new;
end
$$;

create trigger employee_single_headcount
  before insert or update of position_id, status on employee
  for each row execute function employee_single_headcount_guard();

-- ============================================================ Catalogs
create table job_template (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  unit_id         uuid not null references org_unit(id),
  position_id     uuid not null references position(id),
  name            text not null,
  purpose         text not null,
  description     text not null,
  salary_min      numeric(19,4) not null,
  salary_max      numeric(19,4) not null,
  version         integer not null default 1,
  active          boolean not null default true,
  created_by      uuid references user_account(id),
  updated_by      uuid references user_account(id),
  updated_at      timestamptz not null default now(),
  check (salary_max >= salary_min),
  unique (tenant_id, name, version)
);

create table job_template_responsibility (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  template_id   uuid not null references job_template(id) on delete cascade,
  position      smallint not null,
  text          text not null,
  unique (template_id, position)
);

create table job_template_skill (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  template_id   uuid not null references job_template(id) on delete cascade,
  name          text not null,
  required      boolean not null default true
);

create table publication_channel (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  key         text not null,
  name        text not null,
  is_builtin  boolean not null default false,
  active      boolean not null default true,
  unique (tenant_id, key)
);

create table publication_template (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  channel_id      uuid not null references publication_channel(id),
  name            text not null,
  title_pattern   text not null,
  body_template   text not null,
  character_limit integer not null,
  required_fields jsonb not null default '[]',
  active          boolean not null default true
);

create table document_type (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  key             text not null,
  name            text not null,
  is_builtin      boolean not null default false,
  retain_with_candidate boolean not null default true,
  active          boolean not null default true,
  unique (tenant_id, key)
);

create table job_template_document (
  tenant_id     uuid not null references tenant(id),
  template_id   uuid not null references job_template(id) on delete cascade,
  document_type_id uuid not null references document_type(id),
  required      boolean not null default true,
  primary key (template_id, document_type_id)
);

-- ============================================================ Request
create table headcount_request (
  id                  uuid primary key,
  tenant_id           uuid not null references tenant(id),
  kind                text not null check (kind in ('new','replacement','temporary','extension','termination')),
  unit_id             uuid not null references org_unit(id),
  template_id         uuid not null references job_template(id),
  position_id         uuid not null references position(id),
  headcount           smallint not null check (headcount between 1 and 50),
  target_start_date   date,
  justification       text not null,
  budget_monthly      numeric(19,4) not null,
  funding_source      text not null,
  replaces_employee_id uuid references employee(id),
  on_behalf_of_employee_id uuid references employee(id),
  temporary_end_date  date,
  extends_request_id  uuid references headcount_request(id),
  terminates_employee_id uuid references employee(id),
  termination_date    date,
  termination_kind    text check (termination_kind in ('voluntary','involuntary')),
  scheduled_at        timestamptz,
  sent_at             timestamptz,
  status              text not null default 'draft'
                      check (status in ('draft','pending_approval','approved','rejected','cancelled','filled')),
  approval_round      smallint not null default 1,
  requester_id        uuid not null references user_account(id),
  created_at          timestamptz not null default now(),
  check (kind <> 'replacement' or replaces_employee_id is not null),
  check (kind <> 'new' or replaces_employee_id is null),
  check (on_behalf_of_employee_id is null
         or replaces_employee_id is null
         or on_behalf_of_employee_id <> replaces_employee_id)
);

-- V2-007. One active assignment per request; a reassignment closes the previous row and the
-- filtered unique index keeps only one active recruiter at a time.
create table request_assignment (
  id                uuid primary key,
  tenant_id         uuid not null references tenant(id),
  request_id        uuid not null references headcount_request(id),
  recruiter_user_id uuid not null references user_account(id),
  assigned_by       uuid not null references user_account(id),
  assigned_at       timestamptz not null,
  ended_at          timestamptz,
  reason            text,
  active            boolean not null default true
);

create unique index request_assignment_active_uq
on request_assignment (request_id)
where active;

-- A replacement names the person who left. The column check above proves somebody was named;
-- this trigger proves the named person is a terminated employee of the same tenant, which a
-- check constraint cannot read because it lives in another row.
create function headcount_request_replacement_terminated() returns trigger
language plpgsql as $$
begin
  if new.kind = 'replacement' and new.replaces_employee_id is not null then
    if not exists (
      select 1 from employee
       where id = new.replaces_employee_id
         and tenant_id = new.tenant_id
         and status = 'terminated') then
      raise exception 'A replacement request must name an employee of this tenant who has left; % did not.',
        new.replaces_employee_id
        using errcode = 'check_violation',
              constraint = 'headcount_request_replacement_terminated';
    end if;
  end if;
  return new;
end
$$;

create trigger headcount_request_replacement
  before insert or update on headcount_request
  for each row execute function headcount_request_replacement_terminated();

create table request_approval (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  request_id    uuid not null references headcount_request(id),
  round         smallint not null,
  level         smallint not null check (level between 1 and 10),
  decision      text not null check (decision in ('approved','rejected')),
  reason        text,
  actor_id      uuid references user_account(id), -- null when the level had nobody and approved itself
  role_at_decision text not null,
  decided_at    timestamptz not null default now(),
  unique (request_id, round, level)
);

-- V2-041 and V2-043. Fixed approvers: a row belongs to a unit, an organization or the tenant, never
-- to two scopes, and the level repeats only across different scopes.
create table request_approver (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  organization_id uuid references organization(id),
  unit_id         uuid references org_unit(id),
  level           smallint not null check (level between 1 and 10),
  user_id         uuid not null references user_account(id),
  active          boolean not null default true,
  created_at      timestamptz not null,
  check (num_nonnulls(organization_id, unit_id) <= 1)
);

create unique index request_approver_unit_level
on request_approver (tenant_id, unit_id, level)
where unit_id is not null;

create unique index request_approver_organization_level
on request_approver (tenant_id, organization_id, level)
where organization_id is not null;

create unique index request_approver_tenant_level
on request_approver (tenant_id, level)
where unit_id is null and organization_id is null;

-- ============================================================ Vacancy
create table vacancy (
  id                uuid primary key,
  tenant_id         uuid not null references tenant(id),
  request_id        uuid not null references headcount_request(id),
  template_id       uuid not null references job_template(id),
  template_version  integer not null,
  template_snapshot jsonb not null,
  unit_id           uuid not null references org_unit(id),
  position_id       uuid not null references position(id),
  openings          smallint not null check (openings >= 0),
  filled_count      smallint not null default 0,
  visibility        text not null default 'external' check (visibility in ('internal','external')),
  status            text not null default 'open'
                    check (status in ('open','paused','closed_filled','closed_abandoned')),
  target_date       date,
  closed_reason     text,
  created_at        timestamptz not null default now(),
  unique (request_id)
);

create table vacancy_channel (
  id                    uuid primary key,
  tenant_id             uuid not null references tenant(id),
  vacancy_id            uuid not null references vacancy(id) on delete cascade,
  channel_id            uuid not null references publication_channel(id),
  publication_template_id uuid not null references publication_template(id),
  unique (vacancy_id, channel_id)
);

create table publication_record (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  vacancy_channel_id uuid not null references vacancy_channel(id) on delete cascade,
  published_at    timestamptz not null,
  url             text,
  status          text not null check (status in ('published','paused','closed')),
  cost            numeric(19,4) not null default 0,
  recorded_by     uuid not null references user_account(id),
  check (status <> 'published' or url is not null)
);

-- ============================================================ Intake and file
create table stored_file (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  storage_key   text not null,
  sha256        char(64) not null,
  size_bytes    bigint not null check (size_bytes <= 15728640),
  mime          text not null,
  original_name text not null,
  uploaded_by   uuid references user_account(id),
  created_at    timestamptz not null default now(),
  unique (tenant_id, sha256)
);

create table intake (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  message_id      text,
  from_address    text not null,
  subject         text,
  received_at     timestamptz not null,
  file_id         uuid not null references stored_file(id),
  status          text not null default 'unrouted'
                  check (status in ('unrouted','routed','rejected','duplicate')),
  rejection_reason text,
  vacancy_id      uuid references vacancy(id),
  source_channel_id uuid references publication_channel(id),
  candidate_id    uuid references candidate(id),
  unique (tenant_id, message_id)
);

create table candidate (
  id                uuid primary key,
  tenant_id         uuid not null references tenant(id),
  full_name         text not null,
  email             text not null,
  phone             text,
  source_channel_id uuid references publication_channel(id),
  blocked           boolean not null default false,
  anonymized_at     timestamptz,
  last_activity_at  timestamptz not null default now(),
  created_at        timestamptz not null default now()
);
create unique index candidate_email_uq
  on candidate (tenant_id, lower(email)) where anonymized_at is null;

create table candidate_consent (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  candidate_id  uuid not null references candidate(id),
  notice_version text not null,
  accepted_at   timestamptz not null,
  evidence      text not null,
  unique (candidate_id, notice_version)
);

create table candidate_event (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  candidate_id  uuid not null references candidate(id),
  kind          text not null,
  payload       jsonb not null default '{}',
  actor_id      uuid references user_account(id),
  occurred_at   timestamptz not null default now()
);

-- V2-060. The finalist of one application and the handshakes around it.
create table finalist (
  id               uuid primary key,
  tenant_id        uuid not null references tenant(id),
  application_id   uuid not null unique references application(id) on delete cascade,
  status           text not null default 'proposed'
                   check (status in ('proposed','confirmed','validated','rejected','contracted')),
  proposed_by      uuid not null references user_account(id),
  proposed_at      timestamptz not null,
  confirmed_by     uuid references user_account(id),
  confirmed_at     timestamptz,
  validated_by     uuid references user_account(id),
  validated_at     timestamptz,
  rejected_by      uuid references user_account(id),
  rejected_at      timestamptz,
  rejection_reason text,
  created_at       timestamptz not null,
  updated_at       timestamptz not null
);

-- V2-011. The candidate's personal record. The CURP is stored as a hash for the portal check and
-- as a ciphertext for the authorized reader; the clear value never reaches this table.
create table candidate_profile (
  id                     uuid primary key,
  tenant_id              uuid not null references tenant(id),
  candidate_id           uuid not null unique references candidate(id) on delete cascade,
  curp_hash              varchar(64) not null,
  curp_ciphertext        text not null,
  nss_ciphertext         text not null,
  birth_date             date not null,
  photo_file_id          uuid references stored_file(id) on delete set null,
  street                 text not null,
  exterior_number        text not null,
  interior_number        text,
  neighborhood           text not null,
  city                   text not null,
  state                  text not null,
  postal_code            text not null,
  emergency_name         text not null,
  emergency_relationship text not null,
  emergency_phone        text not null,
  created_at             timestamptz not null,
  updated_at             timestamptz not null
);

-- G7. candidate.phone and the address/emergency columns above hold enc:v1: AES-GCM ciphertext
-- for rows written after 1.2.0; legacy plaintext rows remain readable and are rewritten on write.

create index candidate_profile_curp_ix
on candidate_profile (tenant_id, curp_hash);

-- V2-012. One portal access per candidate. The access id is a v4 GUID; the CURP hash is the second
-- factor and the lock is time-based, so no attempt counter can be reset by a restart.
create table candidate_portal_identity (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  candidate_id  uuid not null unique references candidate(id) on delete cascade,
  access_id     uuid not null,
  curp_hash     varchar(64),
  expires_at    timestamptz not null,
  attempts      smallint not null default 0,
  locked_until  timestamptz,
  last_access_at timestamptz,
  created_at    timestamptz not null,
  updated_at    timestamptz not null,
  unique (tenant_id, access_id)
);

-- V2-017. One version of one candidate document. The partial unique index keeps one current row
-- per type; the previous versions stay as history.
create table candidate_document (
  id               uuid primary key,
  tenant_id        uuid not null references tenant(id),
  candidate_id     uuid not null references candidate(id) on delete cascade,
  document_type_id uuid not null references document_type(id),
  file_id          uuid not null references stored_file(id),
  version          smallint not null,
  status           text not null check (status in ('pending', 'approved', 'rejected')),
  review_reason    text,
  reviewed_by      uuid references user_account(id),
  reviewed_at      timestamptz,
  current          boolean not null default true,
  created_at       timestamptz not null
);

create unique index candidate_document_current
on candidate_document (candidate_id, document_type_id)
where current;

-- ============================================================ Pipeline
create table pipeline_stage (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  key         text not null,
  name        text not null,
  kind        text not null check (kind in ('active','rejected','withdrawn')),
  position    smallint not null,
  sla_days    smallint not null default 5,
  unique (tenant_id, key),
  unique (tenant_id, position)
);

create table rejection_reason (
  id        uuid primary key,
  tenant_id uuid not null references tenant(id),
  key       text not null,
  name      text not null,
  active    boolean not null default true,
  builtin   boolean not null default true,
  unique (tenant_id, key)
);

create table application (
  id                uuid primary key,
  tenant_id         uuid not null references tenant(id),
  vacancy_id        uuid not null references vacancy(id),
  candidate_id      uuid not null references candidate(id),
  current_stage_id  uuid not null references pipeline_stage(id),
  previous_stage_id uuid references pipeline_stage(id),
  current_since     timestamptz not null default now(),
  source_channel_id uuid not null references publication_channel(id),
  screening_result  text check (screening_result in ('passed','failed','unknown')),
  needs_review      boolean not null default false,
  status            text not null default 'active' check (status in ('active','closed')),
  unique (vacancy_id, candidate_id),
  check (current_stage_id <> previous_stage_id)
);

-- ============================================================ Questionnaire
create table questionnaire (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  scope           text not null check (scope in ('general','job')),
  job_template_id uuid references job_template(id),
  name            text not null,
  version         integer not null default 1,
  active          boolean not null default true,
  created_at      timestamptz not null default now(),
  check ((scope = 'job') = (job_template_id is not null))
);
create unique index questionnaire_one_active_general
  on questionnaire (tenant_id) where scope = 'general' and active;

create table questionnaire_question (
  id                uuid primary key,
  tenant_id         uuid not null references tenant(id),
  questionnaire_id  uuid not null references questionnaire(id) on delete cascade,
  code              text not null,
  order_no          smallint not null,
  kind              text not null
                    check (kind in ('yes_no','single_choice','multi_choice','number','date','text')),
  prompt            text not null,
  help              text,
  required          boolean not null default true,
  knockout          boolean not null default false,
  red_flag          boolean not null default false,
  options           jsonb not null default '[]',
  expected_value    jsonb,
  unique (questionnaire_id, code),
  unique (questionnaire_id, order_no)
);

create table questionnaire_condition (
  id                     uuid primary key,
  tenant_id              uuid not null references tenant(id),
  question_id            uuid not null unique references questionnaire_question(id) on delete cascade,
  depends_on_question_id uuid not null references questionnaire_question(id),
  operator               text not null
                         check (operator in ('equals','not_equals','in','is_true','is_false','greater_than','less_than')),
  value                  jsonb,
  check (question_id <> depends_on_question_id)
);

create table vacancy_questionnaire (
  tenant_id             uuid not null references tenant(id),
  vacancy_id            uuid not null references vacancy(id) on delete cascade,
  questionnaire_id      uuid not null references questionnaire(id),
  questionnaire_version integer not null,
  primary key (vacancy_id, questionnaire_id)
);

create table screening_decision (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  application_id  uuid not null references application(id),
  result          text not null check (result in ('passed','failed','unknown')),
  answers         jsonb not null default '[]',
  summary         text,
  reason_code     text,
  decided_by      uuid not null references user_account(id),
  decided_at      timestamptz not null default now()
);

create table stage_transition (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  application_id  uuid not null references application(id),
  from_stage_id   uuid references pipeline_stage(id),
  to_stage_id     uuid not null references pipeline_stage(id),
  actor_id        uuid not null references user_account(id),
  reason_code     text,
  occurred_at     timestamptz not null default now()
);

create table competency (
  id        uuid primary key,
  tenant_id uuid not null references tenant(id),
  key       text not null,
  name      text not null,
  weight    numeric(4,3) not null check (weight > 0 and weight <= 1),
  position  smallint not null,
  active    boolean not null default true,
  unique (tenant_id, key),
  unique (tenant_id, position)
);

create table interview (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  application_id uuid not null references application(id),
  stage_id      uuid references interview_stage(id),
  stage_name    text,
  scheduled_at  timestamptz not null,
  duration_min  smallint not null default 45,
  mode          text not null check (mode in ('in_person','phone','video')),
  location      text,
  status        text not null default 'scheduled'
                check (status in ('scheduled','completed','cancelled','no_show')),
  cancel_reason text,
  result        text check (result is null or result in ('passed','failed')),
  result_note   text,
  resulted_at   timestamptz,
  resulted_by   uuid references user_account(id),
  created_by    uuid not null references user_account(id)
);

-- V2-055. Interview stages of one job profile; a template without rows uses the global catalog.
create table interview_stage (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  template_id uuid not null references job_template(id),
  key         text not null,
  name        text not null,
  position    smallint not null check (position between 1 and 20),
  evaluator_level smallint not null default 1 check (evaluator_level between 1 and 10),
  required    boolean not null default true,
  active      boolean not null default true,
  created_at  timestamptz not null,
  unique (template_id, key)
);

create table interview_panel (
  tenant_id     uuid not null references tenant(id),
  interview_id  uuid not null references interview(id) on delete cascade,
  user_id       uuid not null references user_account(id),
  primary key (interview_id, user_id)
);

-- V2-057. Dates offered for an interview; one pending row per interview.
create table interview_proposal (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  interview_id  uuid not null references interview(id) on delete cascade,
  scheduled_at  timestamptz not null,
  status        text not null default 'pending'
                check (status in ('pending','accepted','rejected','superseded')),
  reason        text,
  proposed_by   uuid not null references user_account(id),
  created_at    timestamptz not null,
  responded_by  uuid references user_account(id),
  responded_at  timestamptz
);

create unique index interview_proposal_pending
on interview_proposal (interview_id)
where status = 'pending';

create table interview_feedback (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  interview_id    uuid not null references interview(id),
  interviewer_id  uuid not null references user_account(id),
  version         smallint not null default 1,
  scores          jsonb not null,
  weighted_score  numeric(4,2),
  recommendation  text not null check (recommendation in ('hire','no_hire','undecided')),
  comment         text,
  submitted_at    timestamptz not null default now(),
  unique (interview_id, interviewer_id, version)
);

create table interview_history (
  id                    uuid primary key,
  tenant_id             uuid not null references tenant(id),
  interview_id          uuid not null references interview(id) on delete cascade,
  action                text not null check (action in ('rescheduled','cancelled')),
  previous_scheduled_at timestamptz,
  previous_duration_min smallint,
  previous_mode         text,
  previous_location     text,
  reason                text,
  changed_by            uuid not null references user_account(id),
  changed_at            timestamptz not null default now()
);

-- ============================================================ Closing
create table offer (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  application_id  uuid not null references application(id),
  salary_monthly  numeric(19,4) not null,
  start_date      date not null,
  contract_type   text not null check (contract_type in ('permanent','temporary','internship','other')),
  benefits        text,
  band_override_reason text,
  status          text not null default 'draft'
                  check (status in ('draft','extended','accepted','declined','expired')),
  expires_on      date,
  responded_at    timestamptz,
  response_evidence text,
  created_by      uuid not null references user_account(id),
  unique (application_id)
);

create table contract (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  application_id  uuid not null references application(id),
  contract_template_id uuid references contract_template(id),
  file_id         uuid not null references stored_file(id),
  content_hash    char(64) not null,
  signature_date  date not null,
  signer_name     text not null,
  contract_type   text not null check (contract_type in ('permanent','temporary','internship','other')),
  start_date      date not null,
  end_date        date,
  registered_by   uuid not null references user_account(id),
  registered_at   timestamptz not null default now(),
  unique (application_id),
  check (start_date >= signature_date),
  check (end_date is null or (contract_type = 'temporary' and end_date > start_date))
);

-- V2-069. The tenant's contract templates: one name each, a type and the body RH maintains.
create table contract_template (
  id             uuid primary key,
  tenant_id      uuid not null references tenant(id),
  name           text not null,
  contract_type  text not null check (contract_type in ('permanent','temporary','internship','other')),
  body           text not null,
  active         boolean not null default true,
  created_by     uuid not null references user_account(id),
  created_at     timestamptz not null,
  updated_at     timestamptz not null,
  unique (tenant_id, name)
);

-- V2-071. The appointment where the contract is signed; one scheduled row per application and the
-- previous ones kept as history.
create table signing_appointment (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  application_id uuid not null references application(id),
  scheduled_at  timestamptz not null,
  duration_min  smallint not null default 30 check (duration_min between 15 and 240),
  mode          text not null check (mode in ('in_person','phone','video')),
  place         text,
  status        text not null default 'scheduled'
                check (status in ('scheduled','completed','cancelled','superseded')),
  change_reason text,
  cancel_reason text,
  created_by    uuid not null references user_account(id),
  created_at    timestamptz not null,
  updated_at    timestamptz not null
);

create unique index signing_appointment_one_scheduled
  on signing_appointment (application_id, status)
  where status = 'scheduled';

create table hiring_document (
  id                uuid primary key,
  tenant_id         uuid not null references tenant(id),
  application_id    uuid not null references application(id),
  document_type_id  uuid not null references document_type(id),
  file_id           uuid not null references stored_file(id),
  version           smallint not null default 1,
  uploaded_by       uuid not null references user_account(id),
  uploaded_at       timestamptz not null default now(),
  unique (application_id, document_type_id, version)
);

-- V2-111. One candidate proposal from the agency to a client; one sent row per client and application.
create table client_submission (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  application_id  uuid not null references application(id),
  organization_id uuid not null references organization(id),
  status          text not null default 'sent'
                  check (status in ('sent','accepted','rejected','withdrawn')),
  sent_by         uuid not null references user_account(id),
  sent_at         timestamptz not null,
  responded_by    uuid references user_account(id),
  responded_at    timestamptz,
  reason          text,
  created_at      timestamptz not null,
  updated_at      timestamptz not null
);

create unique index client_submission_one_sent
  on client_submission (application_id, organization_id)
  where status = 'sent';

-- V2-115 and V2-117. The hire from a submission, with the fee it was calculated with.
create table placement (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  application_id  uuid not null unique references application(id),
  submission_id   uuid not null references client_submission(id),
  organization_id uuid not null references organization(id),
  candidate_id    uuid not null references candidate(id),
  vacancy_id      uuid not null references vacancy(id),
  start_date      date not null,
  salary_monthly  numeric(19,4) not null,
  fee_percentage  numeric(5,2) not null check (fee_percentage between 0 and 100),
  fee_amount      numeric(19,4) not null,
  fee_status      text not null default 'pending' check (fee_status in ('pending','paid')),
  created_at      timestamptz not null
);

-- V2-122. The client's commercial settings.
create table client_profile (
  id              uuid primary key,
  tenant_id       uuid not null references tenant(id),
  organization_id uuid not null unique references organization(id) on delete cascade,
  fee_percentage  numeric(5,2) not null default 15 check (fee_percentage between 0 and 100),
  contact_name    text,
  contact_email   text,
  updated_at      timestamptz not null
);

-- ============================================================ Messaging
create table notification_template (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  key         text not null,
  locale      text not null default 'es-MX',
  subject     text not null,
  body        text not null,
  active      boolean not null default true,
  unique (tenant_id, key, locale)
);

create table notification_log (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  template_key  text not null,
  recipient     text not null,
  subject_ref   uuid,
  status        text not null check (status in ('pending','sent','failed','skipped')),
  attempts      smallint not null default 0,
  error_detail  text,
  created_at    timestamptz not null default now(),
  sent_at       timestamptz
);

-- V2-083. One notice in the recipient's application centre; the key and subject render it.
create table in_app_notification (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  user_id       uuid not null references user_account(id) on delete cascade,
  template_key  text not null,
  subject_ref   uuid,
  created_at    timestamptz not null default now(),
  read_at       timestamptz
);

create index in_app_notification_inbox on in_app_notification (user_id, read_at);

-- V2-086. The tenant's event catalogue and the channels each event uses.
create table notification_event (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  key         text not null,
  label       text not null,
  group_name  text not null,
  in_app      boolean not null default true,
  email       boolean not null default true,
  active      boolean not null default true,
  updated_at  timestamptz not null,
  unique (tenant_id, key)
);
```

---

-- ============================================================ Health
-- V2-029. The questionnaire is versioned; a published version is not edited.
create table health_questionnaire (
  id           uuid primary key,
  tenant_id    uuid not null references tenant(id),
  version      integer not null,
  status       text not null check (status in ('draft', 'published', 'retired')),
  published_at timestamptz,
  published_by uuid references user_account(id),
  created_at   timestamptz not null,
  unique (tenant_id, version)
);

create unique index health_questionnaire_published
on health_questionnaire (tenant_id)
where status = 'published';

create table health_question (
  id               uuid primary key,
  tenant_id        uuid not null references tenant(id),
  questionnaire_id uuid not null references health_questionnaire(id) on delete cascade,
  key              text not null,
  text             text not null,
  help_text        text,
  kind             text not null check (kind in ('text', 'single_choice', 'boolean', 'number')),
  position         smallint not null,
  required         boolean not null default false,
  active           boolean not null default true,
  created_at       timestamptz not null,
  unique (questionnaire_id, key)
);

create table health_option (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  question_id uuid not null references health_question(id) on delete cascade,
  key         text not null,
  label       text not null,
  position    smallint not null,
  active      boolean not null default true,
  unique (question_id, key)
);

create table health_answer (
  id               uuid primary key,
  tenant_id        uuid not null references tenant(id),
  candidate_id     uuid not null references candidate(id) on delete cascade,
  questionnaire_id uuid not null references health_questionnaire(id),
  question_id      uuid not null references health_question(id),
  option_id        uuid references health_option(id),
  text_value       text,
  number_value     numeric(19,4),
  boolean_value    boolean,
  submitted_at     timestamptz,
  created_at       timestamptz not null,
  updated_at       timestamptz not null,
  unique (candidate_id, questionnaire_id, question_id)
);

create table health_condition (
  id                 uuid primary key,
  tenant_id          uuid not null references tenant(id),
  question_id        uuid not null references health_question(id) on delete cascade,
  parent_question_id uuid not null references health_question(id),
  parent_option_id   uuid not null references health_option(id),
  effect             text not null check (effect in ('visible', 'required')),
  created_at         timestamptz not null,
  unique (question_id, parent_option_id)
);

create table health_rule (
  id            uuid primary key,
  tenant_id     uuid not null references tenant(id),
  key           text not null,
  name          text not null,
  question_id   uuid not null references health_question(id),
  option_id     uuid not null references health_option(id),
  procedure_key text not null,
  priority      text not null check (priority in ('low', 'medium', 'high')),
  alert_text    text,
  active        boolean not null default true,
  created_at    timestamptz not null,
  unique (tenant_id, key)
);

create table health_procedure (
  id          uuid primary key,
  tenant_id   uuid not null references tenant(id),
  candidate_id uuid not null references candidate(id) on delete cascade,
  rule_id     uuid not null references health_rule(id),
  status      text not null check (status in ('open', 'attended')),
  priority    text not null check (priority in ('low', 'medium', 'high')),
  notes       text,
  assigned_to uuid references user_account(id),
  opened_at   timestamptz not null,
  attended_at timestamptz,
  attended_by uuid references user_account(id)
);

create unique index health_procedure_open
on health_procedure (candidate_id, rule_id)
where status = 'open';

create table health_procedure_log (
  id           uuid primary key,
  tenant_id    uuid not null references tenant(id),
  procedure_id uuid not null references health_procedure(id) on delete cascade,
  actor_id     uuid references user_account(id),
  action       text not null,
  note         text,
  occurred_at  timestamptz not null
);

create table health_access_log (
  id           uuid primary key,
  tenant_id    uuid not null references tenant(id),
  candidate_id uuid not null references candidate(id) on delete cascade,
  actor_id     uuid references user_account(id),
  purpose      text not null,
  occurred_at  timestamptz not null
);

## 4. Index strategy

Every index answers a named query. An index without a query is a write cost with no reader.

| Index | Query it answers |
| :--- | :--- |
| `application (tenant_id, vacancy_id, current_stage_id, current_since)` | Pipeline view and overdue flag: applications of a vacancy grouped by stage, oldest first |
| `application (tenant_id, candidate_id)` | Candidate timeline and duplicate detection before creating an application |
| `application (tenant_id, source_channel_id)` | Source-effectiveness report |
| `interview_stage (template_id, key)` unique | The stages of a job profile, in order |
| `interview_proposal (interview_id)` unique where `status = 'pending'` | The one offer waiting for an answer |
| `stage_transition (tenant_id, application_id, occurred_at)` | Flow history and time-in-stage calculation |
| `screening_decision (tenant_id, application_id, decided_at)` | Latest screening decision and the questionnaire answers it was derived from |
| `headcount_request (tenant_id, status, created_at)` | Approval inbox and requester list |
| `headcount_request (tenant_id, unit_id)` | Requests per unit for the funnel report |
| `request_approver (tenant_id, unit_id, level)` unique | Fixed approver of a unit level |
| `request_approver (tenant_id, organization_id, level)` unique | Fixed approver of an organization level |
| `request_approver (tenant_id, level)` unique where both scopes are null | Fixed approver of the tenant default |
| `employee (tenant_id, position_id)` where `status = 'active'` | Resolve the holder of a position and detect an occupied single-headcount position |
| `employee (tenant_id, manager_id)` | Direct reports of a manager, for a request on behalf of a dependant |
| `employee (tenant_id, termination_date)` | Terminations by month and type for the workforce report |
| `vacancy (tenant_id, status, created_at)` | Open vacancy list |
| `vacancy_channel (tenant_id, channel_id)` | Publication coverage per channel |
| `candidate (tenant_id, last_activity_at)` where `anonymized_at is null` | Retention sweep |
| `candidate (tenant_id, full_name)` with `pg_trgm` | Name search in the intake queue |
| `intake (tenant_id, status, received_at)` | Intake queue, oldest first |
| `stored_file (tenant_id, sha256)` unique | Deduplication on upload |
| `audit_log (tenant_id, occurred_at desc)` | Audit viewer, newest first |
| `audit_log (tenant_id, entity, entity_id)` | Trail of one record |
| `notification_log (tenant_id, status, created_at)` | Outbox sender and failure list |
| `contract (tenant_id, signature_date)` | Hires per period for time-to-fill |
| `refresh_token (token_hash)` unique | Session lookup and replay detection |

Partial indexes are used where the query only reads a subset: `where anonymized_at is null`, `where status = 'pending'`. They are smaller and the planner uses them without a hint.

---

## 5. Deferrals

| Deferred | Trigger | Plan |
| :--- | :--- | :--- |
| Monthly partitioning of `audit_log` | 1,000,000 rows or 200 ms on the viewer query | Range partition by month; the table is append-only, so the migration is a copy and a rename |
| Monthly partitioning of `notification_log` | 500,000 rows | Same pattern |
| Candidate `tsvector` column with a GIN index | Name search over 50,000 rows exceeds NFR-1.1 | Add a generated column; no application change |
| Read replica for reports | A report exceeds NFR-1.4 on the production dataset | Reports move to a connection string that points at the replica |

---

## 6. Seed data

Every tenant is created with:

| Seed | Rows |
| :--- | :--- |
| Roles | 5 |
| Pipeline stages | 8 (6 active, 2 terminal) |
| Publication channels | 4 (LinkedIn, Indeed, Facebook, Otro) |
| Document types | 6 (identificación, comprobante de domicilio, constancia fiscal, título o cédula, resultado de antecedentes, otro) |
| Notification templates | 5 (recibo, rechazo, invitación a entrevista, oferta, contrato registrado) |
| Rejection reasons | 6 (perfil insuficiente, expectativa salarial, sin respuesta, no se presentó, proceso cerrado, otro) |
| Competencies | 5 (conocimiento técnico 0.30, resolución de problemas 0.25, comunicación 0.20, colaboración 0.15, responsabilidad 0.10) |

A seed is data, not schema: [`OPERATIONS.md`](OPERATIONS.md) documents how to reset it without touching business records.
