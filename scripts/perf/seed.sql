-- Cantera performance tenant seed.
--
-- Rebuilds ONLY the `perf` tenant with the dataset the NFRs describe: 50,000 candidates,
-- 50,000 applications, ~150,000 stage transitions, 500 positions, 450 employees, ten
-- vacancies, 50 signed-in users and the client/placement volume the reports read.
--
-- Every insert is set-based (`generate_series`, temporary tables): no row-by-row loops.
-- The script runs as the owner (`cantera`) because it resets data; the API that measures the
-- NFRs runs as `cantera_app`, which does not bypass RLS. Safe to run repeatedly; never point
-- it at a tenant with real data.
--
--   docker exec -i cantera-postgres psql -U cantera -d cantera -v ON_ERROR_STOP=1 \
--     < scripts/perf/seed.sql

\timing off
\set ON_ERROR_STOP on

select set_config('app.allow_health_delete', 'on', false);

do $$
begin
  if not exists (select 1 from tenant where slug = 'perf') then
    raise exception 'Tenant perf does not exist. Provision it first with --provision --slug perf.';
  end if;

  if not exists (
    select 1
    from user_account u
    join tenant t on t.id = u.tenant_id
    where t.slug = 'perf' and u.email = 'perf@cantera.test'
  ) then
    raise exception 'The perf administrator perf@cantera.test is missing.';
  end if;
end
$$;

-- ------------------------------------------------------------------ Context
create temp table perf_ctx as
select
  t.id as tenant_id,
  u.id as admin_id,
  u.password_hash as admin_hash,
  r.id as admin_role_id
from tenant t
join user_account u on u.tenant_id = t.id and u.email = 'perf@cantera.test'
join role r on r.tenant_id = t.id and r.key = 'administrator'
where t.slug = 'perf';

create temp table perf_stages as
select key, id from pipeline_stage where tenant_id = (select tenant_id from perf_ctx);

-- ------------------------------------------------------------------ Reset (tenant scope only)
delete from placement where tenant_id = (select tenant_id from perf_ctx);
delete from client_submission where tenant_id = (select tenant_id from perf_ctx);
delete from client_profile where tenant_id = (select tenant_id from perf_ctx);
delete from signing_appointment where tenant_id = (select tenant_id from perf_ctx);
delete from hiring_document where tenant_id = (select tenant_id from perf_ctx);
delete from contract where tenant_id = (select tenant_id from perf_ctx);
delete from offer where tenant_id = (select tenant_id from perf_ctx);
delete from finalist where tenant_id = (select tenant_id from perf_ctx);

delete from publication_record where tenant_id = (select tenant_id from perf_ctx);
delete from vacancy_channel where tenant_id = (select tenant_id from perf_ctx);
delete from publication_template where tenant_id = (select tenant_id from perf_ctx);
delete from vacancy_questionnaire where tenant_id = (select tenant_id from perf_ctx);
delete from stage_transition where tenant_id = (select tenant_id from perf_ctx);
delete from screening_decision where tenant_id = (select tenant_id from perf_ctx);
delete from interview_feedback where tenant_id = (select tenant_id from perf_ctx);
delete from interview_history where tenant_id = (select tenant_id from perf_ctx);
delete from interview_proposal where tenant_id = (select tenant_id from perf_ctx);
delete from interview_panel where tenant_id = (select tenant_id from perf_ctx);
delete from interview where tenant_id = (select tenant_id from perf_ctx);
delete from application where tenant_id = (select tenant_id from perf_ctx);
delete from intake where tenant_id = (select tenant_id from perf_ctx);
delete from candidate_event where tenant_id = (select tenant_id from perf_ctx);
delete from candidate_consent where tenant_id = (select tenant_id from perf_ctx);
delete from candidate_portal_identity where tenant_id = (select tenant_id from perf_ctx);
delete from candidate_document where tenant_id = (select tenant_id from perf_ctx);
delete from candidate_profile where tenant_id = (select tenant_id from perf_ctx);
delete from health_procedure_log where tenant_id = (select tenant_id from perf_ctx);
delete from health_procedure where tenant_id = (select tenant_id from perf_ctx);
delete from health_access_log where tenant_id = (select tenant_id from perf_ctx);
delete from health_answer where tenant_id = (select tenant_id from perf_ctx);
delete from health_condition where tenant_id = (select tenant_id from perf_ctx);
delete from health_rule where tenant_id = (select tenant_id from perf_ctx);
delete from health_option where tenant_id = (select tenant_id from perf_ctx);
delete from health_question where tenant_id = (select tenant_id from perf_ctx);
delete from health_questionnaire where tenant_id = (select tenant_id from perf_ctx);
delete from candidate where tenant_id = (select tenant_id from perf_ctx);
delete from stored_file where tenant_id = (select tenant_id from perf_ctx);
delete from questionnaire_condition where tenant_id = (select tenant_id from perf_ctx);
delete from questionnaire_question where tenant_id = (select tenant_id from perf_ctx);
delete from questionnaire where tenant_id = (select tenant_id from perf_ctx);
delete from vacancy where tenant_id = (select tenant_id from perf_ctx);

delete from request_assignment where tenant_id = (select tenant_id from perf_ctx);
delete from request_approval where tenant_id = (select tenant_id from perf_ctx);
delete from headcount_request where tenant_id = (select tenant_id from perf_ctx);
delete from request_approver where tenant_id = (select tenant_id from perf_ctx);
delete from notification_log where tenant_id = (select tenant_id from perf_ctx);
delete from in_app_notification where tenant_id = (select tenant_id from perf_ctx);

delete from job_template_document where tenant_id = (select tenant_id from perf_ctx);
delete from job_template_responsibility where tenant_id = (select tenant_id from perf_ctx);
delete from job_template_skill where tenant_id = (select tenant_id from perf_ctx);
delete from job_template where tenant_id = (select tenant_id from perf_ctx);

-- The unit names its manager, so the reference is cleared before the roster goes.
update org_unit set manager_employee_id = null where tenant_id = (select tenant_id from perf_ctx);
delete from employee where tenant_id = (select tenant_id from perf_ctx);
delete from position where tenant_id = (select tenant_id from perf_ctx);
delete from org_unit where tenant_id = (select tenant_id from perf_ctx);
delete from organization where tenant_id = (select tenant_id from perf_ctx) and kind = 'client';
delete from contract_template where tenant_id = (select tenant_id from perf_ctx);

delete from refresh_token
 where user_id in (
   select id from user_account
   where tenant_id = (select tenant_id from perf_ctx) and email like 'perf%@perf.test');
delete from user_role
 where tenant_id = (select tenant_id from perf_ctx)
   and user_id in (
     select id from user_account
     where tenant_id = (select tenant_id from perf_ctx) and email like 'perf%@perf.test');
delete from user_account
 where tenant_id = (select tenant_id from perf_ctx) and email like 'perf%@perf.test';

-- ------------------------------------------------------------------ Users (50 sessions)
insert into user_account (id, tenant_id, email, full_name, password_hash, must_change_password, active, created_at)
select
  ('c0000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  'perf' || g || '@perf.test',
  'Perf User ' || g,
  c.admin_hash,
  false,
  true,
  now() - interval '90 days'
from generate_series(1, 50) g
cross join perf_ctx c;

insert into user_role (user_id, role_id, tenant_id)
select u.id, c.admin_role_id, c.tenant_id
from user_account u
cross join perf_ctx c
where u.tenant_id = c.tenant_id and u.email like 'perf%@perf.test';

create temp table perf_users as
select
  id,
  row_number() over (order by email) as n
from user_account
where tenant_id = (select tenant_id from perf_ctx) and email like 'perf%@perf.test';

-- ------------------------------------------------------------------ Organisation: 10 units, 500 positions
insert into org_unit (id, tenant_id, code, name, parent_id, active, kind, manager_employee_id)
select
  ('30000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  'U' || lpad(g::text, 2, '0'),
  case
    when g = 1 then 'Direccion General'
    when g <= 5 then 'Gerencia ' || (g - 1)
    else 'Area ' || (g - 1)
  end,
  case when g = 1 then null else '30000000-0000-4000-8000-000000000001'::uuid end,
  true,
  case when g = 1 then 'direction' when g <= 5 then 'management' else 'department' end,
  null
from generate_series(1, 10) g
cross join perf_ctx c;

insert into position (id, tenant_id, unit_id, code, title, parent_position_id, single_headcount, active)
select
  ('40000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  ('30000000-0000-4000-8000-' || lpad(((g - 1) / 50 + 1)::text, 12, '0'))::uuid,
  'P' || lpad(g::text, 4, '0'),
  'Puesto ' || g,
  case
    when (g - 1) % 50 = 0 then null
    when (g - 1) % 50 <= 10 then
      ('40000000-0000-4000-8000-' || lpad(((g - 1) / 50 * 50 + 1)::text, 12, '0'))::uuid
    else
      ('40000000-0000-4000-8000-' || lpad(((g - 1) / 50 * 50 + 1 + (((g - 1) % 50 - 11) % 10))::text, 12, '0'))::uuid
  end,
  true,
  true
from generate_series(1, 500) g
cross join perf_ctx c;

-- ------------------------------------------------------------------ 450 employees: 400 active, 50 terminated
-- Forty-five seats per unit are filled, so every unit of the chart has holders.
insert into employee (
  id, tenant_id, employee_number, full_name, work_email, position_id, unit_id, manager_id,
  hire_date, status, termination_type, termination_date, termination_reason)
select
  ('80000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  'E' || lpad(g::text, 4, '0'),
  'Empleado ' || g,
  'empleado' || g || '@perf.test',
  ('40000000-0000-4000-8000-'
    || lpad(((((g - 1) % 10) * 50) + (((g - 1) / 10) + 1))::text, 12, '0'))::uuid,
  ('30000000-0000-4000-8000-' || lpad((((g - 1) % 10) + 1)::text, 12, '0'))::uuid,
  null,
  current_date - ((400 + g % 500))::int,
  case when g <= 400 then 'active' else 'terminated' end,
  case when g <= 400 then null when g % 2 = 0 then 'voluntary' else 'involuntary' end,
  case when g <= 400 then null else current_date - (g % 150) end,
  case when g <= 400 then null else 'Baja de prueba de rendimiento' end
from generate_series(1, 450) g
cross join perf_ctx c;

-- A holder reports to the holder of the parent position.
update employee e
set manager_id = manager.id
from position p
join position parent_position on parent_position.id = p.parent_position_id
join employee manager on manager.position_id = parent_position.id and manager.tenant_id = p.tenant_id
where e.tenant_id = (select tenant_id from perf_ctx)
  and e.position_id = p.id
  and manager.tenant_id = e.tenant_id;

update org_unit u
set manager_employee_id = e.id
from position p
join employee e on e.position_id = p.id and e.tenant_id = p.tenant_id
where u.tenant_id = (select tenant_id from perf_ctx)
  and p.unit_id = u.id
  and p.parent_position_id is null;

-- ------------------------------------------------------------------ 10 job templates
insert into job_template (
  id, tenant_id, unit_id, position_id, name, purpose, description,
  salary_min, salary_max, version, active, created_by, updated_by, updated_at)
select
  ('50000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  ('30000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  ('40000000-0000-4000-8000-' || lpad(((g - 1) * 50 + 1)::text, 12, '0'))::uuid,
  'Perfil ' || g,
  'Cubrir la posicion de la unidad ' || g,
  'Perfil de rendimiento con responsabilidades y habilidades de la unidad ' || g || '.',
  30000 + g * 1000,
  45000 + g * 1000,
  1,
  true,
  c.admin_id,
  c.admin_id,
  now() - interval '120 days'
from generate_series(1, 10) g
cross join perf_ctx c;

-- The checklist of the perf templates. Without these rows the document upload is refused
-- ("the type is not in the checklist") and NFR-1.2 measures a validation error instead of a write.
insert into job_template_document (template_id, document_type_id, tenant_id, required)
select t.id, dt.id, c.tenant_id, true
from job_template t
cross join perf_ctx c
join document_type dt on dt.tenant_id = c.tenant_id and dt.key in ('identification', 'degree')
where t.tenant_id = c.tenant_id;

-- ------------------------------------------------------------------ 200 headcount requests (the first 10 open vacancies)
insert into headcount_request (
  id, tenant_id, kind, unit_id, template_id, position_id, headcount, target_start_date,
  justification, budget_monthly, funding_source, status, approval_round, requester_id,
  created_at, sent_at)
select
  ('70000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  'new',
  ('30000000-0000-4000-8000-' || lpad((((g - 1) % 10) + 1)::text, 12, '0'))::uuid,
  ('50000000-0000-4000-8000-' || lpad((((g - 1) % 10) + 1)::text, 12, '0'))::uuid,
  ('40000000-0000-4000-8000-' || lpad((((g - 1) % 10) * 50 + 1)::text, 12, '0'))::uuid,
  case when g <= 10 then 3 else 1 end,
  current_date + 30,
  'Solicitud de rendimiento para la unidad ' || (((g - 1) % 10) + 1) || '; sostiene la operacion del area.',
  case when g <= 10 then 90000 else 45000 end,
  'Presupuesto de operacion',
  case when g <= 10 then 'approved' when g % 3 = 0 then 'pending_approval' else 'approved' end,
  1,
  c.admin_id,
  -- The ten requests behind the vacancies are older than every seeded contract, so the
  -- time-to-fill report never reads a hire registered before its request was sent. Candidates
  -- reach 729 days back and contracts add 25, so the approval goes back 780 days.
  case when g <= 10 then now() - interval '780 days'
       else now() - ((g % 240) || ' days')::interval end,
  case when g <= 10 then now() - interval '780 days' + interval '1 hour'
       else now() - ((g % 240) || ' days')::interval + interval '1 hour' end
from generate_series(1, 200) g
cross join perf_ctx c;

insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
select
  gen_random_uuid(),
  r.tenant_id,
  r.id,
  1,
  1,
  'approved',
  null,
  null,
  'automatic',
  r.sent_at + interval '1 hour'
from headcount_request r
where r.tenant_id = (select tenant_id from perf_ctx);

insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
select
  gen_random_uuid(),
  r.tenant_id,
  r.id,
  1,
  2,
  'approved',
  null,
  r.requester_id,
  'administrator',
  r.sent_at + interval '2 days'
from headcount_request r
where r.tenant_id = (select tenant_id from perf_ctx)
  and r.status = 'approved';

-- ------------------------------------------------------------------ 10 vacancies
insert into vacancy (
  id, tenant_id, request_id, template_id, template_version, template_snapshot, unit_id,
  position_id, openings, filled_count, visibility, status, target_date, created_at)
select
  ('60000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  ('70000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  ('50000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  1,
  jsonb_build_object(
    'name', 'Perfil ' || g,
    'positionTitle', 'Puesto ' || ((g - 1) * 50 + 1),
    'unitName', 'Unidad ' || g,
    'purpose', 'Cubrir la posicion de la unidad ' || g,
    'description', 'Perfil de rendimiento con responsabilidades y habilidades de la unidad ' || g || '.',
    'salaryMin', 30000 + g * 1000,
    'salaryMax', 45000 + g * 1000,
    'version', 1,
    'responsibilities', jsonb_build_array('Responsabilidad principal de la unidad ' || g),
    'skills', '[]'::jsonb,
    'documents', '[]'::jsonb),
  ('30000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  ('40000000-0000-4000-8000-' || lpad(((g - 1) * 50 + 1)::text, 12, '0'))::uuid,
  3,
  0,
  'external',
  'open',
  current_date + 30,
  now() - ((g % 60 + 30) || ' days')::interval
from generate_series(1, 10) g
cross join perf_ctx c;

-- ------------------------------------------------------------------ 50,000 candidates (last 24 months)
create temp table perf_candidates as
select
  gen_random_uuid() as id,
  g,
  now() - (((g % 700) + 30) || ' days')::interval as created_at,
  (
    select pc.id
    from publication_channel pc
    where pc.tenant_id = c.tenant_id
      and pc.key = (array['linkedin', 'facebook', 'indeed'])[(g % 3) + 1]
    limit 1
  ) as channel_id
from generate_series(1, 50000) g
cross join perf_ctx c;

insert into candidate (id, tenant_id, full_name, email, phone, source_channel_id, last_activity_at, created_at)
select
  pc.id,
  c.tenant_id,
  'Candidato ' || pc.g,
  'cand-' || pc.g || '@perf.test',
  '+52550000' || lpad(pc.g::text, 4, '0'),
  pc.channel_id,
  pc.created_at + interval '2 days',
  pc.created_at
from perf_candidates pc
cross join perf_ctx c;

-- ------------------------------------------------------------------ 50,000 applications
-- 1,000 on the pipeline vacancy; 10,000 in Received on the write vacancy (k6 moves them);
-- the rest spread over eight vacancies and every stage, plus 500 hires for the reports.
create temp table perf_applications as
with base as (
  select
    pc.*,
    case
      when pc.g <= 1000 then '60000000-0000-4000-8000-000000000001'::uuid
      when pc.g <= 11000 then '60000000-0000-4000-8000-000000000002'::uuid
      else ('60000000-0000-4000-8000-' || lpad((((pc.g - 11001) % 8) + 3)::text, 12, '0'))::uuid
    end as vacancy_id,
    case
      when pc.g <= 1000 then
        case when pc.g <= 250 then 'received'
             when pc.g <= 550 then 'screening'
             when pc.g <= 800 then 'interview'
             else 'finalist'
        end
      when pc.g <= 11000 then 'received'
      else
        case
          when pc.g % 20 < 1 then 'received'
          when pc.g % 20 < 5 then 'screening'
          when pc.g % 20 < 14 then 'interview'
          when pc.g % 20 < 18 then 'finalist'
          else 'rejected'
        end
    end as stage_key
  from perf_candidates pc
)
select
  gen_random_uuid() as id,
  b.id as candidate_id,
  b.vacancy_id,
  b.channel_id,
  b.created_at,
  st.id as current_stage_id,
  previous.id as previous_stage_id,
  case b.stage_key
    when 'received' then 1
    when 'screening' then 2
    when 'interview' then 3
    when 'finalist' then 4
    else 5
  end as depth,
  case when b.stage_key = 'rejected' then 'closed' else 'active' end as status
from base b
join perf_stages st on st.key = b.stage_key
left join perf_stages previous on previous.key = case b.stage_key
  when 'screening' then 'received'
  when 'interview' then 'screening'
  when 'finalist' then 'interview'
  when 'rejected' then 'finalist'
  else null
end;

insert into application (
  id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id,
  current_since, source_channel_id, status, needs_review)
select
  a.id,
  c.tenant_id,
  a.vacancy_id,
  a.candidate_id,
  a.current_stage_id,
  a.previous_stage_id,
  a.created_at + (a.depth * interval '3 days'),
  a.channel_id,
  a.status,
  false
from perf_applications a
cross join perf_ctx c;

-- ------------------------------------------------------------------ ~155,000 stage transitions
insert into stage_transition (id, tenant_id, application_id, from_stage_id, to_stage_id, actor_id, occurred_at)
select
  gen_random_uuid(),
  c.tenant_id,
  a.id,
  case s.step when 1 then null when 2 then received.id when 3 then screening.id when 4 then interview.id else finalist.id end,
  case s.step when 1 then received.id when 2 then screening.id when 3 then interview.id when 4 then finalist.id else rejected.id end,
  c.admin_id,
  a.created_at + (s.step * interval '3 days')
from perf_applications a
cross join perf_ctx c
join perf_stages received on received.key = 'received'
join perf_stages screening on screening.key = 'screening'
join perf_stages interview on interview.key = 'interview'
join perf_stages finalist on finalist.key = 'finalist'
join perf_stages rejected on rejected.key = 'rejected'
join generate_series(1, 6) s(step) on s.step <= a.depth;

-- ------------------------------------------------------------------ 1,000 interviews with a panel
insert into interview (
  id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status,
  created_by, stage_id, stage_name, result, result_note, resulted_at, resulted_by)
select
  ('d0000000-0000-4000-8000-' || lpad(h.n::text, 12, '0'))::uuid,
  c.tenant_id,
  h.id,
  h.created_at + interval '8 days',
  45,
  case when h.n % 3 = 0 then 'phone' when h.n % 3 = 1 then 'video' else 'in_person' end,
  'https://meet.example.test/perf',
  'completed',
  c.admin_id,
  null,
  'Entrevista',
  case when h.n % 5 = 0 then 'failed' else 'passed' end,
  'Entrevista de rendimiento',
  h.created_at + interval '8 days',
  c.admin_id
from (
  select id, created_at, row_number() over (order by id) as n
  from perf_applications
  where depth >= 3
  order by id
  limit 1000
) h
cross join perf_ctx c;

-- 150 upcoming interviews: the reads profile asks for the next 30 days, which is the agenda
-- a recruiter actually opens, not a year of history.
insert into interview (
  id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status,
  created_by, stage_id, stage_name, result, result_note, resulted_at, resulted_by)
select
  ('d1000000-0000-4000-8000-' || lpad(h.n::text, 12, '0'))::uuid,
  c.tenant_id,
  h.id,
  now() + ((h.n % 30) || ' days')::interval + interval '9 hours',
  45,
  case when h.n % 3 = 0 then 'phone' when h.n % 3 = 1 then 'video' else 'in_person' end,
  'https://meet.example.test/perf',
  'scheduled',
  c.admin_id,
  null,
  'Entrevista',
  null,
  null,
  null,
  null
from (
  select id, row_number() over (order by id) as n
  from perf_applications
  where depth >= 3
  order by id
  offset 1000
  limit 150
) h
cross join perf_ctx c;

insert into interview_panel (interview_id, user_id, tenant_id)
select i.id, c.admin_id, c.tenant_id
from interview i
cross join perf_ctx c
where i.tenant_id = c.tenant_id;

insert into interview_panel (interview_id, user_id, tenant_id)
select i.id, u.id, c.tenant_id
from (
  select id, row_number() over (order by id) as n
  from interview
  where tenant_id = (select tenant_id from perf_ctx)
) i
join perf_users u on u.n = ((i.n % 50) + 1)
cross join perf_ctx c;

-- ------------------------------------------------------------------ 500 hires: offer, contract, stored file
create temp table perf_hires as
select *
from (
  select
    a.id as application_id,
    a.created_at,
    row_number() over (order by a.id) as n
  from perf_applications a
  where a.depth = 4
) ranked
where ranked.n <= 500;

insert into stored_file (id, tenant_id, storage_key, sha256, size_bytes, mime, original_name, uploaded_by, created_at)
select
  ('90000000-0000-4000-8000-' || lpad(n::text, 12, '0'))::uuid,
  c.tenant_id,
  'tenants/' || replace(c.tenant_id::text, '-', '') || '/contracts/contract-' || n || '.pdf',
  md5('contract-' || n) || md5('perf-file-' || n),
  20000,
  'application/pdf',
  'contrato-' || n || '.pdf',
  c.admin_id,
  h.created_at + interval '22 days'
from perf_hires h
cross join perf_ctx c;

insert into contract_template (id, tenant_id, name, contract_type, body, active, created_by, created_at, updated_at)
select
  ('e0000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  'Plantilla ' || g,
  case when g % 4 = 0 then 'temporary' when g % 4 = 1 then 'permanent' when g % 4 = 2 then 'internship' else 'other' end,
  'Contrato de rendimiento numero ' || g || '.',
  true,
  c.admin_id,
  now() - interval '200 days',
  now() - interval '200 days'
from generate_series(1, 10) g
cross join perf_ctx c;

insert into offer (
  id, tenant_id, application_id, salary_monthly, start_date, contract_type, benefits,
  status, expires_on, responded_at, created_by)
select
  ('f0000000-0000-4000-8000-' || lpad(h.n::text, 12, '0'))::uuid,
  c.tenant_id,
  h.application_id,
  35000 + (h.n % 20) * 1000,
  (h.created_at + interval '25 days')::date,
  'permanent',
  'Prestaciones de ley',
  'accepted',
  (h.created_at + interval '35 days')::date,
  h.created_at + interval '24 days',
  c.admin_id
from perf_hires h
cross join perf_ctx c;

insert into contract (
  id, tenant_id, application_id, file_id, content_hash, signature_date, signer_name,
  contract_type, start_date, registered_by, registered_at, contract_template_id)
select
  ('a1000000-0000-4000-8000-' || lpad(h.n::text, 12, '0'))::uuid,
  c.tenant_id,
  h.application_id,
  ('90000000-0000-4000-8000-' || lpad(h.n::text, 12, '0'))::uuid,
  md5('contract-' || h.n) || md5('perf-file-' || h.n),
  (h.created_at + interval '23 days')::date,
  'Candidato del contrato ' || h.n,
  'permanent',
  (h.created_at + interval '25 days')::date,
  c.admin_id,
  h.created_at + interval '25 days',
  ('e0000000-0000-4000-8000-' || lpad(((h.n % 10) + 1)::text, 12, '0'))::uuid
from perf_hires h
cross join perf_ctx c;

-- The hire walks the last two stages so the funnel and the SLA read a complete trail.
insert into stage_transition (id, tenant_id, application_id, from_stage_id, to_stage_id, actor_id, occurred_at)
select gen_random_uuid(), c.tenant_id, h.application_id, finalist.id, offer.id, c.admin_id, h.created_at + interval '24 days'
from perf_hires h
cross join perf_ctx c
join perf_stages finalist on finalist.key = 'finalist'
join perf_stages offer on offer.key = 'offer';

insert into stage_transition (id, tenant_id, application_id, from_stage_id, to_stage_id, actor_id, occurred_at)
select gen_random_uuid(), c.tenant_id, h.application_id, offer.id, hired.id, c.admin_id, h.created_at + interval '25 days'
from perf_hires h
cross join perf_ctx c
join perf_stages offer on offer.key = 'offer'
join perf_stages hired on hired.key = 'hired';

update application a
set current_stage_id = hired.id,
    previous_stage_id = offer.id,
    current_since = h.created_at + interval '25 days'
from perf_hires h
cross join perf_ctx c
join perf_stages offer on offer.key = 'offer'
join perf_stages hired on hired.key = 'hired'
where a.id = h.application_id and a.tenant_id = c.tenant_id;

-- ------------------------------------------------------------------ 20 clients, 200 submissions, 200 placements
insert into organization (id, tenant_id, code, name, legal_name, rfc, kind, parent_organization_id, active, created_at)
select
  ('b1000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  'C' || lpad(g::text, 2, '0'),
  'Cliente ' || g,
  'Cliente ' || g || ', S.A. de C.V.',
  null,
  'client',
  null,
  true,
  now() - interval '300 days'
from generate_series(1, 20) g
cross join perf_ctx c;

insert into client_profile (id, tenant_id, organization_id, fee_percentage, contact_name, contact_email, updated_at)
select
  gen_random_uuid(),
  c.tenant_id,
  ('b1000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  15 + (g % 5),
  'Contacto ' || g,
  'contacto' || g || '@cliente.test',
  now()
from generate_series(1, 20) g
cross join perf_ctx c;

create temp table perf_placed as
select *
from (
  select
    a.id as application_id,
    a.created_at,
    row_number() over (order by a.id) as n
  from perf_applications a
  where a.depth = 4
    and a.id not in (select application_id from perf_hires)
) ranked
where ranked.n <= 200;

insert into client_submission (
  id, tenant_id, application_id, organization_id, status, sent_by, sent_at,
  responded_by, responded_at, reason, created_at, updated_at)
select
  ('b2000000-0000-4000-8000-' || lpad(p.n::text, 12, '0'))::uuid,
  c.tenant_id,
  p.application_id,
  ('b1000000-0000-4000-8000-' || lpad(((p.n % 20) + 1)::text, 12, '0'))::uuid,
  'accepted',
  c.admin_id,
  p.created_at + interval '20 days',
  c.admin_id,
  p.created_at + interval '22 days',
  null,
  p.created_at + interval '20 days',
  p.created_at + interval '22 days'
from perf_placed p
cross join perf_ctx c;

insert into placement (
  id, tenant_id, application_id, submission_id, organization_id, candidate_id, vacancy_id,
  start_date, salary_monthly, fee_percentage, fee_amount, fee_status, created_at)
select
  ('b3000000-0000-4000-8000-' || lpad(p.n::text, 12, '0'))::uuid,
  c.tenant_id,
  p.application_id,
  ('b2000000-0000-4000-8000-' || lpad(p.n::text, 12, '0'))::uuid,
  ('b1000000-0000-4000-8000-' || lpad(((p.n % 20) + 1)::text, 12, '0'))::uuid,
  a.candidate_id,
  a.vacancy_id,
  (p.created_at + interval '30 days')::date,
  40000 + (p.n % 10) * 1000,
  15 + (p.n % 5),
  (40000 + (p.n % 10) * 1000) * (15 + (p.n % 5)) / 100,
  case when p.n % 2 = 0 then 'paid' else 'pending' end,
  p.created_at + interval '22 days'
from perf_placed p
cross join perf_ctx c
join application a on a.id = p.application_id;

-- ------------------------------------------------------------------ Publication cost (cost per hire)
insert into publication_template (id, tenant_id, channel_id, name, title_pattern, body_template, character_limit, required_fields, active)
select
  ('b4000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid,
  c.tenant_id,
  pc.id,
  'Plantilla ' || pc.key,
  '{{title}}',
  '{{body}}',
  2000,
  '[]'::jsonb,
  true
from (
  select id, key, row_number() over (order by key) as g
  from publication_channel
  where tenant_id = (select tenant_id from perf_ctx) and key in ('linkedin', 'facebook', 'indeed')
) pc
cross join perf_ctx c;

insert into vacancy_channel (id, tenant_id, vacancy_id, channel_id, publication_template_id)
select
  gen_random_uuid(),
  c.tenant_id,
  v.vacancy_id,
  t.channel_id,
  t.id
from (
  select
    ('60000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid as vacancy_id,
    g
  from generate_series(1, 10) g
) v
cross join perf_ctx c
join publication_template t on t.tenant_id = c.tenant_id and t.id in (
  select id from publication_template where tenant_id = c.tenant_id order by id limit 2
);

insert into publication_record (id, tenant_id, vacancy_channel_id, published_at, url, status, cost, recorded_by)
select
  gen_random_uuid(),
  c.tenant_id,
  vc.id,
  v.created_at,
  'https://jobs.example.test/perf/' || right(vc.id::text, 6),
  'published',
  2500,
  c.admin_id
from vacancy_channel vc
cross join perf_ctx c
join vacancy v on v.id = vc.vacancy_id
where vc.tenant_id = c.tenant_id;

-- ------------------------------------------------------------------ 1,000 in-app notifications
insert into in_app_notification (id, tenant_id, user_id, template_key, subject_ref, created_at, read_at)
select
  gen_random_uuid(),
  c.tenant_id,
  u.id,
  'request.approved',
  null,
  now() - ((i * 3) || ' hours')::interval,
  case when i % 3 = 0 then now() - ((i * 2) || ' hours')::interval else null end
from perf_users u
cross join generate_series(1, 20) i
cross join perf_ctx c;

-- ------------------------------------------------------------------ Statistics
analyze tenant;
analyze user_account;
analyze user_role;
analyze org_unit;
analyze position;
analyze employee;
analyze job_template;
analyze headcount_request;
analyze request_approval;
analyze vacancy;
analyze candidate;
analyze application;
analyze stage_transition;
analyze interview;
analyze interview_panel;
analyze offer;
analyze contract;
analyze contract_template;
analyze stored_file;
analyze organization;
analyze client_profile;
analyze client_submission;
analyze placement;
analyze publication_template;
analyze vacancy_channel;
analyze publication_record;
analyze in_app_notification;

-- ------------------------------------------------------------------ Counts for the runbook
select 'candidates' as table_name, count(*) as rows from candidate where tenant_id = (select tenant_id from perf_ctx)
union all select 'applications', count(*) from application where tenant_id = (select tenant_id from perf_ctx)
union all select 'stage_transitions', count(*) from stage_transition where tenant_id = (select tenant_id from perf_ctx)
union all select 'positions', count(*) from position where tenant_id = (select tenant_id from perf_ctx)
union all select 'employees_active', count(*) from employee where tenant_id = (select tenant_id from perf_ctx) and status = 'active'
union all select 'employees_terminated', count(*) from employee where tenant_id = (select tenant_id from perf_ctx) and status = 'terminated'
union all select 'vacancies', count(*) from vacancy where tenant_id = (select tenant_id from perf_ctx)
union all select 'interviews', count(*) from interview where tenant_id = (select tenant_id from perf_ctx)
union all select 'contracts', count(*) from contract where tenant_id = (select tenant_id from perf_ctx)
union all select 'placements', count(*) from placement where tenant_id = (select tenant_id from perf_ctx)
union all select 'users', count(*) from user_account where tenant_id = (select tenant_id from perf_ctx) and email like 'perf%@perf.test'
order by table_name;
