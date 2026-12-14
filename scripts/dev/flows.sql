-- Cantera development flows for the `acme` tenant.
--
-- Rebuilds the transactional pipeline on top of scripts/dev/seed.sql: requests in every state of
-- the approval chain, ninety applications spread from received to contracted (twelve curated and
-- seventy-eight by volume), interviews with panel and scorecards, finalists in all four states,
-- offers extended and accepted, and one registered contract with its signing appointment and the
-- employee it creates.
--
-- The same run seeds the agency side (a client organization with its fee profile, submissions and
-- placements) and a published health questionnaire with submitted answers, rules and procedures.
-- scripts/dev/flows.ps1 links the portal access and saves the candidate record through the API
-- after this file, so the portal flow is demo-ready.
--
-- Run scripts/dev/seed.ps1 first: this file reuses its units, templates, vacancies, channels,
-- users and document types. It clears the tenant's applications, candidates and flow requests.
--
-- The two file hashes arrive as session settings because the publisher writes the PDFs:
--
--   psql -v ON_ERROR_STOP=1 -v slug=acme -v contract_sha=... -v doc_sha=... -f flows.sql
--
-- scripts/dev/flows.ps1 does that, and writes both files into the app's storage volume.

\set ON_ERROR_STOP on

select set_config('cantera.seed_slug', :'slug', false);
select set_config('cantera.doc_sha', :'doc_sha', false);
select set_config('cantera.doc_size', :'doc_size', false);
select set_config('cantera.contract_sha', :'contract_sha', false);
select set_config('cantera.contract_size', :'contract_size', false);

-- The consultation log is append-only; the reset below is the one place that removes it.
select set_config('app.allow_health_delete', 'on', false);

begin;

do $$
declare
  v_slug text := current_setting('cantera.seed_slug');
  doc_sha text := current_setting('cantera.doc_sha');
  doc_size bigint := current_setting('cantera.doc_size')::bigint;
  contract_sha text := current_setting('cantera.contract_sha');
  contract_size bigint := current_setting('cantera.contract_size')::bigint;

  t uuid;
  admin uuid;
  reclutador uuid;
  rh uuid;
  director uuid;
  gerente_tec uuid;
  gerente_com uuid;
  gerente_ope uuid;
  gerente_peo uuid;

  st1 uuid; st2 uuid; st3 uuid; st4 uuid; st5 uuid; st6 uuid; st7 uuid; st8 uuid;
  ch_linkedin uuid; ch_indeed uuid; ch_computrabajo uuid; ch_facebook uuid; ch_occ uuid;
  ch_bolsa uuid; ch_other uuid;

  doc_ident uuid; doc_degree uuid; doc_address uuid; doc_recom uuid; doc_licencia uuid;
  doc_antecedentes uuid; doc_confid uuid;

  tpl_dev uuid; tpl_dat uuid; tpl_sre uuid; tpl_ven uuid; tpl_mkt uuid; tpl_pmo uuid; tpl_sop uuid; tpl_qa uuid;

  v1 uuid; v2 uuid; v3 uuid; v4 uuid; v5 uuid; v6 uuid; v7 uuid; v8 uuid; v9 uuid;

  req_id uuid;
  cand_id uuid;
  app_id uuid;
  v_vac uuid;
  client_org uuid;
  ch_id uuid;
  stage_ids uuid[];
  flow_path int[];
  screening_result text;
  len int;
  idx int;
  prev uuid;
  cur uuid;
  when_at timestamptz;
  k int;
  file_doc uuid := 'a7300000-0000-4000-8000-000000000001';
  file_contract uuid := 'a7400000-0000-4000-8000-000000000001';
  contract_id uuid := 'a7500000-0000-4000-8000-000000000001';
  appt_id uuid := 'a7600000-0000-4000-8000-000000000001';
  package text[] := array['identification', 'degree', 'address_proof', 'carta_recomendacion', 'licencia_conducir', 'constancia_no_antecedentes'];
  doc_id uuid;
  i int;
  v int;
  s int;
  g int;
  step int;
  person text;
  first_names text[] := array[
    'Alejandra', 'Braulio', 'Cecilia', 'Damián', 'Estefanía', 'Fabián', 'Gabriela',
    'Hugo', 'Irene', 'Joaquín', 'Karla', 'Leonardo', 'Mariana', 'Néstor', 'Olivia',
    'Pascual', 'Quetzalli', 'Rodrigo', 'Salma', 'Teodoro', 'Úrsula', 'Víctor',
    'Wendy', 'Yamil'];
  last_names text[] := array[
    'Acosta', 'Bautista', 'Cabrera', 'Delgado', 'Escobedo', 'Fuentes', 'Galván',
    'Herrera', 'Ibarra', 'Juárez', 'Lozano', 'Mejía', 'Nava', 'Orozco', 'Padilla',
    'Quiroz', 'Rosales', 'Soto', 'Tapia', 'Urbina', 'Valdez', 'Zamora', 'Zúñiga',
    'Arroyo'];
begin
  select id into t from tenant where slug = v_slug;
  if t is null then
    raise exception 'Tenant "%" does not exist. Provision it first.', v_slug;
  end if;

  select id into admin from user_account where tenant_id = t and email = 'admin@acme.test';
  select id into reclutador from user_account where tenant_id = t and email = 'reclutador@acme.test';
  select id into rh from user_account where tenant_id = t and email = 'rh@acme.test';
  select id into director from user_account where tenant_id = t and email = 'director@acme.test';
  select id into gerente_tec from user_account where tenant_id = t and email = 'gerente.tecnologia@acme.test';
  select id into gerente_com from user_account where tenant_id = t and email = 'gerente.comercial@acme.test';
  select id into gerente_ope from user_account where tenant_id = t and email = 'gerente.operaciones@acme.test';
  select id into gerente_peo from user_account where tenant_id = t and email = 'gerente.personas@acme.test';

  select array_agg(id order by position) into stage_ids from pipeline_stage where tenant_id = t;
  st1 := stage_ids[1]; st2 := stage_ids[2]; st3 := stage_ids[3]; st4 := stage_ids[4];
  st5 := stage_ids[5]; st6 := stage_ids[6]; st7 := stage_ids[7]; st8 := stage_ids[8];

  select id into ch_linkedin from publication_channel where tenant_id = t and key = 'linkedin';
  select id into ch_indeed from publication_channel where tenant_id = t and key = 'indeed';
  select id into ch_computrabajo from publication_channel where tenant_id = t and key = 'computrabajo';
  select id into ch_facebook from publication_channel where tenant_id = t and key = 'facebook';
  select id into ch_occ from publication_channel where tenant_id = t and key = 'occ_mundial';
  select id into ch_bolsa from publication_channel where tenant_id = t and key = 'bolsa_universitaria';
  select id into ch_other from publication_channel where tenant_id = t and key = 'other';

  select id into doc_ident from document_type where tenant_id = t and key = 'identification';
  select id into doc_degree from document_type where tenant_id = t and key = 'degree';
  select id into doc_address from document_type where tenant_id = t and key = 'address_proof';
  select id into doc_recom from document_type where tenant_id = t and key = 'carta_recomendacion';
  select id into doc_licencia from document_type where tenant_id = t and key = 'licencia_conducir';
  select id into doc_antecedentes from document_type where tenant_id = t and key = 'constancia_no_antecedentes';
  select id into doc_confid from document_type where tenant_id = t and key = 'carta_confidencialidad';

  v1 := '80000000-0000-4000-8000-000000000001'; v2 := '80000000-0000-4000-8000-000000000002';
  v3 := '80000000-0000-4000-8000-000000000003'; v4 := '80000000-0000-4000-8000-000000000004';
  v5 := '80000000-0000-4000-8000-000000000005'; v6 := '80000000-0000-4000-8000-000000000006';
  v7 := '80000000-0000-4000-8000-000000000007'; v8 := '80000000-0000-4000-8000-000000000008';
  v9 := '80000000-0000-4000-8000-000000000009';
  tpl_dev := '30000000-0000-4000-8000-000000000007';
  tpl_qa  := '30000000-0000-4000-8000-000000000009';
  tpl_dat := '30000000-0000-4000-8000-000000000010';
  tpl_sre := '30000000-0000-4000-8000-000000000011';
  tpl_ven := '30000000-0000-4000-8000-000000000012';
  tpl_mkt := '30000000-0000-4000-8000-000000000013';
  tpl_pmo := '30000000-0000-4000-8000-000000000014';
  tpl_sop := '30000000-0000-4000-8000-000000000015';

  -- ------------------------------------------------------------------ Reset
  delete from placement where tenant_id = t;
  delete from client_submission where tenant_id = t;
  delete from client_profile where tenant_id = t;
  delete from signing_appointment where tenant_id = t;
  delete from hiring_document where tenant_id = t;
  delete from contract where tenant_id = t;
  delete from employee where tenant_id = t and id = 'd2000000-0000-4000-8000-000000000001';
  delete from offer where tenant_id = t;
  delete from finalist where tenant_id = t;
  delete from interview_feedback where tenant_id = t;
  delete from interview_history where tenant_id = t;
  delete from interview_panel where tenant_id = t;
  delete from interview where tenant_id = t;
  delete from stage_transition where tenant_id = t;
  delete from screening_decision where tenant_id = t;
  delete from application where tenant_id = t;
  delete from intake where tenant_id = t;
  delete from candidate_event where tenant_id = t;
  delete from candidate_consent where tenant_id = t;
  delete from candidate_portal_identity where tenant_id = t;
  delete from health_procedure_log where tenant_id = t;
  delete from health_procedure where tenant_id = t;
  delete from health_access_log where tenant_id = t;
  delete from health_answer where tenant_id = t;
  delete from health_condition where tenant_id = t;
  delete from health_rule where tenant_id = t;
  delete from health_option where tenant_id = t;
  delete from health_question where tenant_id = t;
  delete from health_questionnaire where tenant_id = t;
  delete from candidate_document where tenant_id = t;
  delete from candidate_profile where tenant_id = t;
  delete from candidate where tenant_id = t;
  delete from stored_file where tenant_id = t;

  delete from request_assignment where tenant_id = t and request_id::text like '72000000%';
  delete from request_approval where tenant_id = t and request_id::text like '72000000%';
  delete from headcount_request where tenant_id = t and id::text like '72000000%';

  -- The contract flow fills vacancy 6; a rerun puts it back to open before rebuilding it.
  update vacancy set filled_count = 0, openings = 1, closed_reason = null, status = 'open'
   where tenant_id = t and id = v6;
  update headcount_request set status = 'approved'
   where tenant_id = t and id = '70000000-0000-4000-8000-000000000006';

  -- ------------------------------------------------- Approval chain examples
  -- 1. Draft: the requester has not sent it.
  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                 target_start_date, justification, budget_monthly, funding_source, status,
                                 approval_round, requester_id, created_at, sent_at)
  values ('72000000-0000-4000-8000-000000000001', t, 'new',
          '10000000-0000-4000-8000-000000000007', tpl_dev, '20000000-0000-4000-8000-000000000007', 2,
          current_date + 45, 'Refuerzo del equipo de desarrollo para el siguiente trimestre.',
          95000, 'Presupuesto de operación', 'draft', 1, reclutador, now() - interval '1 day', null);

  -- 2. Waiting for the first level: the technology manager has not decided.
  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                 target_start_date, justification, budget_monthly, funding_source, status,
                                 approval_round, requester_id, created_at, sent_at)
  values ('72000000-0000-4000-8000-000000000002', t, 'new',
          '10000000-0000-4000-8000-000000000003', tpl_ven, '20000000-0000-4000-8000-000000000012', 1,
          current_date + 35, 'Abrir el corredor Bajío con un ejecutivo dedicado.',
          62000, 'Presupuesto de operación', 'pending_approval', 1, reclutador,
          now() - interval '3 days', now() - interval '2 days');

  insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
  values ('72100000-0000-4000-8000-000000000017', t, '72000000-0000-4000-8000-000000000002', 1, 1,
          'approved', null, null, 'automatic', now() - interval '2 days');

  -- 3. First level approved, waiting for the director.
  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                 target_start_date, justification, budget_monthly, funding_source, status,
                                 approval_round, requester_id, created_at, sent_at)
  values ('72000000-0000-4000-8000-000000000003', t, 'new',
          '10000000-0000-4000-8000-000000000010', tpl_dat, '20000000-0000-4000-8000-000000000010', 1,
          current_date + 30, 'El tablero de operación ya no se sostiene con medio analista.',
          42000, 'Presupuesto de operación', 'pending_approval', 1, reclutador,
          now() - interval '6 days', now() - interval '5 days');

  insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at) values
    ('72100000-0000-4000-8000-000000000011', t, '72000000-0000-4000-8000-000000000003', 1, 1,
     'approved', null, null, 'automatic', now() - interval '5 days'),
    ('72100000-0000-4000-8000-000000000012', t, '72000000-0000-4000-8000-000000000003', 1, 2,
     'approved', 'Cabe en el presupuesto del trimestre.', gerente_tec, 'Gerente de Tecnología',
     now() - interval '4 days');

  -- 4. Replacement of an employee who resigned: first level approved, waiting for the director.
  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                 target_start_date, justification, budget_monthly, funding_source, status,
                                 approval_round, requester_id, created_at, sent_at, replaces_employee_id)
  values ('72000000-0000-4000-8000-000000000004', t, 'replacement',
          '10000000-0000-4000-8000-000000000015', '30000000-0000-4000-8000-000000000016',
          '20000000-0000-4000-8000-000000000053', 1,
          current_date + 25, 'Cubrir la baja de una especialista de reclutamiento para no frenar las vacantes.',
          30000, 'Presupuesto de operación', 'pending_approval', 1, reclutador,
          now() - interval '5 days', now() - interval '4 days',
          'd0000000-0000-4000-8000-000000000053');

  insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at) values
    ('72100000-0000-4000-8000-000000000013', t, '72000000-0000-4000-8000-000000000004', 1, 1,
     'approved', null, null, 'automatic', now() - interval '4 days'),
    ('72100000-0000-4000-8000-000000000014', t, '72000000-0000-4000-8000-000000000004', 1, 2,
     'approved', 'La plaza ya estaba presupuestada.', gerente_peo, 'Gerente de Personas',
     now() - interval '3 days');

  -- 5. Temporary coverage for a peak season: waiting for the first level.
  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                 target_start_date, justification, budget_monthly, funding_source, status,
                                 approval_round, requester_id, created_at, sent_at, temporary_end_date)
  values ('72000000-0000-4000-8000-000000000005', t, 'temporary',
          '10000000-0000-4000-8000-000000000014', tpl_sop, '20000000-0000-4000-8000-000000000015', 1,
          current_date + 15, 'Refuerzo de soporte durante el cierre de año.',
          22000, 'Presupuesto de operación', 'pending_approval', 1, reclutador,
          now() - interval '2 days', now() - interval '1 day', current_date + 120);

  insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
  values ('72100000-0000-4000-8000-000000000018', t, '72000000-0000-4000-8000-000000000005', 1, 1,
          'approved', null, null, 'automatic', now() - interval '1 day');

  -- 6. Extension of an approved request: first level approved, waiting for the director.
  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                 target_start_date, justification, budget_monthly, funding_source, status,
                                 approval_round, requester_id, created_at, sent_at, extends_request_id)
  values ('72000000-0000-4000-8000-000000000006', t, 'extension',
          '10000000-0000-4000-8000-000000000007', tpl_dev, '20000000-0000-4000-8000-000000000007', 1,
          current_date + 60, 'Extender la plaza temporal aprobada en el primer trimestre.',
          56000, 'Presupuesto de operación', 'pending_approval', 1, reclutador,
          now() - interval '4 days', now() - interval '3 days',
          '70000000-0000-4000-8000-000000000001');

  insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at) values
    ('72100000-0000-4000-8000-000000000015', t, '72000000-0000-4000-8000-000000000006', 1, 1,
     'approved', null, null, 'automatic', now() - interval '3 days'),
    ('72100000-0000-4000-8000-000000000016', t, '72000000-0000-4000-8000-000000000006', 1, 2,
     'approved', 'El cliente renovó por un año.', gerente_tec, 'Gerente de Tecnología',
     now() - interval '2 days');

  -- 7. Termination: the person leaves, and the request releases the seat.
  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                 target_start_date, justification, budget_monthly, funding_source, status,
                                 approval_round, requester_id, created_at, sent_at, scheduled_at,
                                 terminates_employee_id, termination_date, termination_kind)
  values ('72000000-0000-4000-8000-000000000007', t, 'termination',
          '10000000-0000-4000-8000-000000000016', '30000000-0000-4000-8000-000000000017',
          '20000000-0000-4000-8000-000000000054', 1,
          current_date + 15, 'Baja voluntaria de una analista de nómina; su último día es el indicado.',
          0, 'Presupuesto de operación', 'pending_approval', 1, reclutador,
          now() - interval '1 day', now(), now(),
          'd0000000-0000-4000-8000-000000000054', current_date + 15, 'voluntary');

  insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
  values ('72100000-0000-4000-8000-000000000019', t, '72000000-0000-4000-8000-000000000007', 1, 1,
          'approved', null, null, 'automatic', now());

  -- The recruiter is assigned to every approved request that has no assignment yet.
  insert into request_assignment (id, tenant_id, request_id, recruiter_user_id, assigned_by, assigned_at, reason, active)
  select gen_random_uuid(), t, r.id, reclutador, admin, now() - interval '20 days',
         'Asignación inicial del reclutador.', true
    from headcount_request r
   where r.tenant_id = t
     and r.status in ('approved', 'filled')
     and not exists (select 1 from request_assignment a where a.request_id = r.id and a.active);

  -- ------------------------------------------------------ Pipeline examples
  create temporary table flow_apps (
    n int primary key,
    full_name text not null,
    email text not null,
    vacancy_id uuid not null,
    channel_id uuid not null,
    path int[] not null,
    screening text,
    stage text not null) on commit drop;

  insert into flow_apps (n, full_name, email, vacancy_id, channel_id, path, screening, stage) values
    (1, 'Valeria Ríos',      'candidato.flujo01@example.test', v1, ch_linkedin,     array[1],           null,     'received'),
    (2, 'Iván Pardo',        'candidato.flujo02@example.test', v1, ch_linkedin,     array[1, 2, 7],     'failed', 'rejected'),
    (3, 'Emilio Zavala',     'candidato.flujo03@example.test', v1, ch_indeed,       array[1, 2],        'passed', 'screening'),
    (4, 'Regina Solís',      'candidato.flujo04@example.test', v2, ch_indeed,       array[1, 2, 3],     'passed', 'interview'),
    (5, 'Tomás Aguilar',     'candidato.flujo05@example.test', v2, ch_computrabajo, array[1, 2, 3],     'passed', 'interview'),
    (6, 'Camila Serrano',    'candidato.flujo06@example.test', v3, ch_computrabajo, array[1, 2, 3, 4],  'passed', 'finalist'),
    (7, 'Nicolás Ferrer',    'candidato.flujo07@example.test', v4, ch_linkedin,     array[1, 2, 3, 4],  'passed', 'finalist'),
    (8, 'Ximena Duarte',     'candidato.flujo08@example.test', v5, ch_linkedin,     array[1, 2, 3, 4, 5], 'passed', 'offer'),
    (9, 'Bruno Cáceres',     'candidato.flujo09@example.test', v6, ch_indeed,       array[1, 2, 3, 4, 5, 6], 'passed', 'hired'),
    (10, 'Paula Esquivel',   'candidato.flujo10@example.test', v7, ch_facebook,     array[1, 2, 3, 4, 5], 'passed', 'offer'),
    (11, 'Renata Ochoa',     'candidato.flujo11@example.test', v8, ch_facebook,     array[1, 2, 3, 4, 7], 'passed', 'rejected'),
    (12, 'Diego Castro',     'candidato.flujo12@example.test', v9, ch_occ,          array[1, 2, 3, 7],  'passed', 'rejected');

  for k in 1..12 loop
    select vacancy_id, channel_id, path, screening
      into v_vac, ch_id, flow_path, screening_result
      from flow_apps where flow_apps.n = k;

    cand_id := ('f2000000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid;
    app_id := ('f3000000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid;
    len := array_length(flow_path, 1);

    insert into candidate (id, tenant_id, full_name, email, phone, source_channel_id, blocked,
                           last_activity_at, created_at)
    select cand_id, t, full_name, email, '+52 81 5555 ' || lpad(k::text, 4, '0'), channel_id,
           false, now() - interval '1 day', now() - (25 + k) * interval '1 day'
      from flow_apps where flow_apps.n = k;

    insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id,
                             current_since, source_channel_id, screening_result, status, needs_review)
    values (app_id, t, v_vac, cand_id, stage_ids[flow_path[len]],
            case when len = 1 then null else stage_ids[flow_path[len - 1]] end,
            now() - (len * 2 + (12 - k)) * interval '1 day', ch_id, screening_result,
            case when flow_path[len] in (7, 8) then 'closed' else 'active' end, false);

    -- One transition per step, oldest first, so Tiempos and the funnel have a trail.
    prev := null;
    for idx in 1..len loop
      cur := stage_ids[flow_path[idx]];
      when_at := now() - ((len - idx) * 2 + (12 - k)) * interval '1 day';

      insert into stage_transition (id, tenant_id, application_id, from_stage_id, to_stage_id, actor_id, occurred_at)
      values (gen_random_uuid(), t, app_id, prev, cur,
              case when flow_path[idx] in (4, 6) then director
                   when flow_path[idx] = 3 then gerente_tec
                   else reclutador end,
              when_at);

      prev := cur;
    end loop;

    if k = 2 then
      insert into screening_decision (id, tenant_id, application_id, result, answers, summary, reason_code, decided_by, decided_at)
      values ('a2400000-0000-4000-8000-000000000002', t, app_id, 'failed',
              '[{"code": "autorizacion_datos", "value": false}]'::jsonb,
              'No autorizó el tratamiento de sus datos; el filtro lo descarta.',
              'insufficient_profile', reclutador, now() - interval '8 days');
    elsif k > 2 then
      insert into screening_decision (id, tenant_id, application_id, result, answers, summary, reason_code, decided_by, decided_at)
      values (('a2400000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid, t, app_id, 'passed',
              '[{"code": "disponibilidad_viaje", "value": true}, {"code": "expectativa_salarial", "value": 45000}]'::jsonb,
              'Cumple el perfil y la banda salarial del puesto.', null,
              reclutador, now() - ((12 - k) + 6) * interval '1 day');
    end if;
  end loop;

  -- ---------------------------------------------- Applicant volume, six per vacancy
  -- Ninety applications in total once these are added: enough for the pipeline, the funnel and the
  -- review queue to look like a real week, with a deterministic mix of stages and channels.
  for v in 1..13 loop
    for s in 1..6 loop
      g := (v - 1) * 6 + s;
      cand_id := ('f4000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid;
      app_id := ('f5000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid;
      person := first_names[((g - 1) % 24) + 1] || ' ' || last_names[((g - 1) % 24) + 1] || ' ' ||
                last_names[((g + 5) % 24) + 1];

      ch_id := case g % 7
        when 0 then ch_linkedin
        when 1 then ch_indeed
        when 2 then ch_computrabajo
        when 3 then ch_facebook
        when 4 then ch_occ
        when 5 then ch_bolsa
        else ch_other end;

      step := case g % 7
        when 0 then 1 when 1 then 1 when 2 then 2 when 3 then 2
        when 4 then 3 when 5 then 4 else 7 end;

      flow_path := case step
        when 1 then array[1]
        when 2 then array[1, 2]
        when 3 then array[1, 2, 3]
        when 4 then array[1, 2, 3, 4]
        else case when g % 2 = 0 then array[1, 2, 3, 7] else array[1, 2, 7] end
      end;
      len := array_length(flow_path, 1);

      screening_result := case
        when step = 1 then null
        when step = 7 and len = 3 and g % 3 = 0 then 'failed'
        else 'passed' end;

      insert into candidate (id, tenant_id, full_name, email, phone, source_channel_id, blocked,
                             last_activity_at, created_at)
      values (cand_id, t, person, 'postulante' || lpad(g::text, 3, '0') || '@example.test',
              '+52 81 4444 ' || lpad(g::text, 4, '0'), ch_id, false,
              now() - (g % 6 + 1) * interval '1 day', now() - (18 + (g % 40)) * interval '1 day');

      insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id,
                               current_since, source_channel_id, screening_result, status, needs_review)
      values (app_id, t, ('80000000-0000-4000-8000-' || lpad(v::text, 12, '0'))::uuid, cand_id,
              stage_ids[flow_path[len]],
              case when len = 1 then null else stage_ids[flow_path[len - 1]] end,
              now() - (g % 9 + 1) * interval '1 day', ch_id, screening_result,
              case when flow_path[len] in (7, 8) then 'closed' else 'active' end,
              (g % 11 = 0));

      prev := null;
      for idx in 1..len loop
        cur := stage_ids[flow_path[idx]];

        insert into stage_transition (id, tenant_id, application_id, from_stage_id, to_stage_id, actor_id, occurred_at)
        values (gen_random_uuid(), t, app_id, prev, cur,
                case when flow_path[idx] = 4 then director
                     when flow_path[idx] = 3 then gerente_tec
                     else reclutador end,
                now() - ((len - idx) * 2 + (g % 9) + 1) * interval '1 day');

        prev := cur;
      end loop;

      if screening_result = 'failed' then
        insert into screening_decision (id, tenant_id, application_id, result, answers, summary, reason_code, decided_by, decided_at)
        values (('f6000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid, t, app_id, 'failed',
                '[{"code": "autorizacion_datos", "value": false}]'::jsonb,
                'No autorizó el tratamiento de sus datos en el filtro.', 'insufficient_profile',
                reclutador, now() - (g % 9 + 2) * interval '1 day');
      elsif screening_result = 'passed' then
        insert into screening_decision (id, tenant_id, application_id, result, answers, summary, reason_code, decided_by, decided_at)
        values (('f6000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid, t, app_id, 'passed',
                '[{"code": "disponibilidad_viaje", "value": true}, {"code": "expectativa_salarial", "value": 40000}]'::jsonb,
                'Pasa el filtro con la banda del puesto.', null,
                reclutador, now() - (g % 9 + 2) * interval '1 day');
      end if;

      -- The volume finalists are proposed but not yet confirmed, so the comparison has rows.
      if step = 4 then
        insert into finalist (id, tenant_id, application_id, status, proposed_by, proposed_at,
                              created_at, updated_at)
        values (('f8000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid, t, app_id, 'proposed',
                reclutador, now() - interval '2 days', now() - interval '3 days', now() - interval '2 days');
      end if;

      -- A fraction of the interview stage has an appointment on the calendar.
      if step = 3 and g % 4 = 0 then
        insert into interview (id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status,
                               created_by, stage_id, stage_name)
        values (('f7000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid, t, app_id,
                now() + interval '2 days', 45, 'video', 'https://meet.example.test/volumen-' || g, 'scheduled',
                reclutador, ('31000000-0000-4000-8000-' || lpad(((v + 6) * 10 + 1)::text, 12, '0'))::uuid,
                'Entrevista técnica');

        insert into interview_panel (interview_id, user_id, tenant_id) values
          (('f7000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid, gerente_tec, t),
          (('f7000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid, reclutador, t);
      end if;
    end loop;
  end loop;

  -- --------------------------------------------------------------- Interviews
  -- 4: scheduled next week, with a two-person panel.
  insert into interview (id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status,
                         created_by, stage_id, stage_name)
  values ('a2000000-0000-4000-8000-000000000004', t, 'f3000000-0000-4000-8000-000000000004',
          now() + interval '3 days', 45, 'video', 'https://meet.example.test/dev-junior', 'scheduled',
          reclutador, '31000000-0000-4000-8000-000000000081', 'Entrevista técnica');

  insert into interview_panel (interview_id, user_id, tenant_id) values
    ('a2000000-0000-4000-8000-000000000004', gerente_tec, t),
    ('a2000000-0000-4000-8000-000000000004', reclutador, t);

  insert into interview_history (id, tenant_id, interview_id, action, previous_scheduled_at, previous_duration_min,
                                 previous_mode, previous_location, reason, changed_by, changed_at)
  values ('a2300000-0000-4000-8000-000000000004', t, 'a2000000-0000-4000-8000-000000000004',
          'rescheduled', now() - interval '5 days', 45, 'video', 'https://meet.example.test/dev-junior-0',
          'El candidato pidió mover la entrevista un día.', reclutador, now() - interval '4 days');

  -- 5: completed and passed, with two scorecards.
  insert into interview (id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status,
                         created_by, stage_id, stage_name, result, result_note, resulted_at, resulted_by)
  values ('a2000000-0000-4000-8000-000000000005', t, 'f3000000-0000-4000-8000-000000000005',
          now() - interval '6 days', 60, 'video', 'https://meet.example.test/dev-junior-2', 'completed',
          reclutador, '31000000-0000-4000-8000-000000000082', 'Entrevista con el gerente',
          'passed', 'Resolvió el ejercicio y explicó sus decisiones con claridad.',
          now() - interval '5 days', gerente_tec);

  insert into interview_panel (interview_id, user_id, tenant_id) values
    ('a2000000-0000-4000-8000-000000000005', gerente_tec, t),
    ('a2000000-0000-4000-8000-000000000005', gerente_com, t);

  insert into interview_feedback (id, tenant_id, interview_id, interviewer_id, version, scores, weighted_score,
                                  recommendation, comment, submitted_at) values
    ('a2200000-0000-4000-8000-000000000011', t, 'a2000000-0000-4000-8000-000000000005', gerente_tec, 1,
     '{"technical": 4, "problem_solving": 4, "communication": 4, "collaboration": 3, "ownership": 4}'::jsonb,
     3.85, 'hire', 'Buen nivel técnico para el puesto; conviene acompañarlo en el primer trimestre.',
     now() - interval '5 days'),
    ('a2200000-0000-4000-8000-000000000012', t, 'a2000000-0000-4000-8000-000000000005', gerente_com, 1,
     '{"technical": 4, "problem_solving": 5, "communication": 4, "collaboration": 4, "ownership": 5}'::jsonb,
     4.35, 'hire', 'Comunica bien y pregunta antes de asumir; encaja con el equipo.',
     now() - interval '5 days');

  insert into interview_history (id, tenant_id, interview_id, action, previous_scheduled_at, previous_duration_min,
                                 previous_mode, previous_location, reason, changed_by, changed_at)
  values ('a2300000-0000-4000-8000-000000000005', t, 'a2000000-0000-4000-8000-000000000005',
          'rescheduled', now() - interval '8 days', 45, 'video', 'https://meet.example.test/dev-junior-1',
          'Se movió para que el gerente comercial pudiera estar en el panel.', gerente_tec,
          now() - interval '7 days');

  -- 12: completed and failed at the first technical stage.
  insert into interview (id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status,
                         created_by, stage_id, stage_name, result, result_note, resulted_at, resulted_by)
  values ('a2000000-0000-4000-8000-000000000012', t, 'f3000000-0000-4000-8000-000000000012',
          now() - interval '3 days', 45, 'in_person', 'Oficinas corporativas, Sala 2', 'completed',
          reclutador, '31000000-0000-4000-8000-000000000151', 'Entrevista técnica',
          'failed', 'No completó el diagnóstico ni explicó el procedimiento.',
          now() - interval '3 days', gerente_ope);

  insert into interview_panel (interview_id, user_id, tenant_id) values
    ('a2000000-0000-4000-8000-000000000012', gerente_ope, t),
    ('a2000000-0000-4000-8000-000000000012', reclutador, t);

  insert into interview_feedback (id, tenant_id, interview_id, interviewer_id, version, scores, weighted_score,
                                  recommendation, comment, submitted_at)
  values ('a2200000-0000-4000-8000-000000000021', t, 'a2000000-0000-4000-8000-000000000012', gerente_ope, 1,
          '{"technical": 2, "problem_solving": 1, "communication": 2, "collaboration": 2, "ownership": 1}'::jsonb,
          1.65, 'no_hire', 'No alcanzó el mínimo técnico para la plaza de soporte.',
          now() - interval '3 days');

  -- ----------------------------------------------------------------- Finalists
  insert into finalist (id, tenant_id, application_id, status, proposed_by, proposed_at, confirmed_by, confirmed_at,
                        validated_by, validated_at, rejected_by, rejected_at, rejection_reason, created_at, updated_at) values
    ('a4000000-0000-4000-8000-000000000006', t, 'f3000000-0000-4000-8000-000000000006', 'proposed',
     reclutador, now() - interval '2 days', null, null, null, null, null, null, null,
     now() - interval '3 days', now() - interval '2 days'),
    ('a4000000-0000-4000-8000-000000000007', t, 'f3000000-0000-4000-8000-000000000007', 'confirmed',
     reclutador, now() - interval '6 days', gerente_tec, now() - interval '4 days', null, null, null, null, null,
     now() - interval '7 days', now() - interval '4 days'),
    ('a4000000-0000-4000-8000-000000000008', t, 'f3000000-0000-4000-8000-000000000008', 'validated',
     reclutador, now() - interval '10 days', gerente_tec, now() - interval '8 days', director, now() - interval '6 days',
     null, null, null, now() - interval '11 days', now() - interval '6 days'),
    ('a4000000-0000-4000-8000-000000000009', t, 'f3000000-0000-4000-8000-000000000009', 'contracted',
     reclutador, now() - interval '20 days', gerente_tec, now() - interval '18 days', director, now() - interval '16 days',
     null, null, null, now() - interval '21 days', now() - interval '1 day'),
    ('a4000000-0000-4000-8000-000000000010', t, 'f3000000-0000-4000-8000-000000000010', 'validated',
     reclutador, now() - interval '8 days', gerente_com, now() - interval '6 days', director, now() - interval '4 days',
     null, null, null, now() - interval '9 days', now() - interval '4 days'),
    ('a4000000-0000-4000-8000-000000000011', t, 'f3000000-0000-4000-8000-000000000011', 'rejected',
     reclutador, now() - interval '7 days', null, null, null, null, gerente_ope, now() - interval '5 days',
     'Perfil insuficiente: no acreditó la experiencia requerida para el proyecto.', now() - interval '8 days', now() - interval '5 days');

  -- -------------------------------------------------------------------- Offers
  insert into offer (id, tenant_id, application_id, salary_monthly, start_date, contract_type, benefits,
                     band_override_reason, status, expires_on, responded_at, response_evidence, created_by) values
    ('a5000000-0000-4000-8000-000000000008', t, 'f3000000-0000-4000-8000-000000000008', 52000,
     current_date + 25, 'permanent', 'Seguro de gastos médicos mayores, vales de despensa y fondo de ahorro.',
     null, 'extended', current_date + 5, null, null, reclutador),
    ('a5000000-0000-4000-8000-000000000009', t, 'f3000000-0000-4000-8000-000000000009', 38000,
     current_date + 20, 'permanent', 'Seguro de gastos médicos mayores y vales de despensa.',
     null, 'accepted', current_date - 2, now() - interval '1 day',
     'Correo del candidato aceptando la oferta y confirmando la fecha de ingreso.', reclutador),
    ('a5000000-0000-4000-8000-000000000010', t, 'f3000000-0000-4000-8000-000000000010', 30000,
     current_date + 18, 'permanent', 'Vales de despensa y seguro de vida.',
     null, 'accepted', current_date - 3, now() - interval '2 days',
     'Carta de aceptación firmada por la candidata.', reclutador);

  -- -------------------------------------------------- Contract, hire and roster
  insert into stored_file (id, tenant_id, storage_key, sha256, size_bytes, mime, original_name, uploaded_by, created_at) values
    (file_doc, t, 'tenants/' || replace(t::text, '-', '') || '/' || doc_sha, doc_sha, doc_size,
     'application/pdf', 'expediente-candidato.pdf', admin, now() - interval '10 days'),
    (file_contract, t, 'tenants/' || replace(t::text, '-', '') || '/' || contract_sha, contract_sha, contract_size,
     'application/pdf', 'contrato-firmado.pdf', admin, now() - interval '1 day');

  -- Candidate 9 and 10 carry the record the contract gate reads: the three required types approved.
  for k in 9..10 loop
    cand_id := ('f2000000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid;

    insert into candidate_document (id, tenant_id, candidate_id, document_type_id, file_id, version, status,
                                    review_reason, reviewed_by, reviewed_at, current, created_at) values
      (('a7100000-0000-4000-8000-' || lpad((k * 10 + 1)::text, 12, '0'))::uuid, t, cand_id, doc_ident,
       file_doc, 1, 'approved', null, admin, now() - interval '4 days', true, now() - interval '6 days'),
      (('a7100000-0000-4000-8000-' || lpad((k * 10 + 2)::text, 12, '0'))::uuid, t, cand_id, doc_degree,
       file_doc, 1, 'approved', null, admin, now() - interval '4 days', true, now() - interval '6 days'),
      (('a7100000-0000-4000-8000-' || lpad((k * 10 + 3)::text, 12, '0'))::uuid, t, cand_id, doc_address,
       file_doc, 1, 'approved', null, admin, now() - interval '4 days', true, now() - interval '6 days'),
      (('a7100000-0000-4000-8000-' || lpad((k * 10 + 4)::text, 12, '0'))::uuid, t, cand_id, doc_recom,
       file_doc, 1, 'pending', null, null, null, true, now() - interval '5 days'),
      (('a7100000-0000-4000-8000-' || lpad((k * 10 + 5)::text, 12, '0'))::uuid, t, cand_id, doc_licencia,
       file_doc, 1, 'rejected', 'La licencia está vencida; se pidió una copia vigente.',
       admin, now() - interval '3 days', true, now() - interval '5 days');
  end loop;

  -- The hiring checklist of the commercial template: every type present.
  for k in 9..10 loop
    app_id := ('f3000000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid;
    for i in 1..array_length(package, 1) loop
      select id into doc_id from document_type where tenant_id = t and key = package[i];

      insert into hiring_document (id, tenant_id, application_id, document_type_id, file_id, version,
                                   uploaded_by, uploaded_at)
      values (('a7200000-0000-4000-8000-' || lpad((k * 100 + i)::text, 12, '0'))::uuid, t, app_id, doc_id,
              file_doc, 1, admin, now() - interval '2 days');
    end loop;
  end loop;

  insert into signing_appointment (id, tenant_id, application_id, scheduled_at, duration_min, mode, place, status,
                                   change_reason, cancel_reason, created_by, created_at, updated_at) values
    (appt_id, t, 'f3000000-0000-4000-8000-000000000009', now() - interval '1 day', 30, 'in_person',
     'Oficinas corporativas, Sala 1', 'completed', null, null, reclutador,
     now() - interval '3 days', now() - interval '1 day'),
    ('a7600000-0000-4000-8000-000000000002', t, 'f3000000-0000-4000-8000-000000000010', now() + interval '4 days', 30,
     'in_person', 'Oficinas corporativas, Sala 2', 'scheduled', null, null, reclutador,
     now() - interval '2 days', now() - interval '2 days');

  insert into contract (id, tenant_id, application_id, file_id, content_hash, signature_date, signer_name,
                        contract_type, start_date, registered_by, registered_at, contract_template_id, end_date)
  values (contract_id, t, 'f3000000-0000-4000-8000-000000000009', file_contract, contract_sha,
          current_date - 1, 'Bruno Cáceres', 'permanent', current_date + 20, admin, now() - interval '1 day',
          'c1000000-0000-4000-8000-000000000001', null);

  -- The hire joins the roster from the vacancy, as RegisterAsync does.
  insert into employee (id, tenant_id, employee_number, full_name, work_email, position_id, unit_id,
                        manager_id, hire_date, status, created_at)
  values ('d2000000-0000-4000-8000-000000000001', t,
          'EMP-' || upper(right(replace('f3000000-0000-4000-8000-000000000009'::text, '-', ''), 12)),
          'Bruno Cáceres', 'candidato.flujo09@example.test',
          '20000000-0000-4000-8000-000000000012', '10000000-0000-4000-8000-000000000011',
          'd0000000-0000-4000-8000-000000000025', current_date + 20, 'active', now() - interval '1 day');

  -- The domain's RegisterHire takes a chair: openings down, filled up, and the last chair closes it.
  update vacancy set openings = greatest(openings - 1, 0), filled_count = filled_count + 1,
                     status = 'closed_filled', closed_reason = 'filled'
   where tenant_id = t and id = v6;
  update headcount_request set status = 'filled'
   where tenant_id = t and id = '70000000-0000-4000-8000-000000000006';

  insert into candidate_event (id, tenant_id, candidate_id, kind, payload, actor_id, occurred_at)
  values ('a7700000-0000-4000-8000-000000000009', t, 'f2000000-0000-4000-8000-000000000009', 'hired',
          jsonb_build_object('contractId', 'a7500000-0000-4000-8000-000000000001',
                             'vacancyId', v6::text,
                             'stageId', st6::text),
          admin, now() - interval '1 day');

  -- ------------------------------------------- Client, submissions and placements
  -- The agency side of the demo: one client organization, its fee profile, four submissions
  -- (accepted, sent and rejected) and the two placements that follow the accepted ones.
  insert into organization (id, tenant_id, code, name, legal_name, rfc, kind,
                            parent_organization_id, active, created_at)
  values ('0f000000-0000-4000-8000-000000000002', t, 'norte-sur', 'Norte Sur',
          'Norte Sur, S.A. de C.V.', 'NSR240115QX3', 'client', null, true,
          now() - interval '120 days')
  on conflict (tenant_id, code) do update
     set name = excluded.name,
         legal_name = excluded.legal_name,
         rfc = excluded.rfc,
         kind = excluded.kind,
         active = true;

  select id into client_org from organization where tenant_id = t and code = 'norte-sur';

  insert into client_profile (id, tenant_id, organization_id, fee_percentage, contact_name,
                              contact_email, updated_at)
  values ('b0000000-0000-4000-8000-000000000001', t, client_org, 18, 'Patricia Luna',
          'patricia.luna@nortesur.test', now() - interval '20 days')
  on conflict (organization_id) do update
     set fee_percentage = excluded.fee_percentage,
         contact_name = excluded.contact_name,
         contact_email = excluded.contact_email,
         updated_at = excluded.updated_at;

  insert into client_submission (id, tenant_id, application_id, organization_id, status, sent_by,
                                 sent_at, responded_by, responded_at, reason, created_at, updated_at) values
    ('b1000000-0000-4000-8000-000000000009', t, 'f3000000-0000-4000-8000-000000000009', client_org,
     'accepted', reclutador, now() - interval '20 days', admin, now() - interval '18 days', null,
     now() - interval '20 days', now() - interval '18 days'),
    ('b1000000-0000-4000-8000-000000000010', t, 'f3000000-0000-4000-8000-000000000010', client_org,
     'accepted', reclutador, now() - interval '12 days', admin, now() - interval '10 days', null,
     now() - interval '12 days', now() - interval '10 days'),
    ('b1000000-0000-4000-8000-000000000008', t, 'f3000000-0000-4000-8000-000000000008', client_org,
     'sent', reclutador, now() - interval '2 days', null, null, null,
     now() - interval '2 days', now() - interval '2 days'),
    ('b1000000-0000-4000-8000-000000000007', t, 'f3000000-0000-4000-8000-000000000007', client_org,
     'rejected', reclutador, now() - interval '15 days', admin, now() - interval '13 days',
     'El perfil no acredita la experiencia mínima que pide la cuenta para el proyecto.',
     now() - interval '15 days', now() - interval '13 days');

  insert into placement (id, tenant_id, application_id, submission_id, organization_id, candidate_id,
                         vacancy_id, start_date, salary_monthly, fee_percentage, fee_amount, fee_status,
                         created_at) values
    ('b2000000-0000-4000-8000-000000000009', t, 'f3000000-0000-4000-8000-000000000009',
     'b1000000-0000-4000-8000-000000000009', client_org, 'f2000000-0000-4000-8000-000000000009', v6,
     current_date + 20, 38000, 18, 6840, 'paid', now() - interval '18 days'),
    ('b2000000-0000-4000-8000-000000000010', t, 'f3000000-0000-4000-8000-000000000010',
     'b1000000-0000-4000-8000-000000000010', client_org, 'f2000000-0000-4000-8000-000000000010', v7,
     current_date + 18, 30000, 18, 5400, 'pending', now() - interval '10 days');

  -- ------------------------------------------------------- Health questionnaire
  -- One published version with six questions, option conditions and two rules. Candidates 9 and
  -- 10 submit complete records; candidate 8 leaves a draft, so the dashboard shows both states.
  insert into health_questionnaire (id, tenant_id, version, status, published_at, published_by, created_at)
  values ('c2000000-0000-4000-8000-000000000001', t, 1, 'published', now() - interval '30 days',
          admin, now() - interval '31 days');

  insert into health_question (id, tenant_id, questionnaire_id, key, text, help_text, kind, position,
                               required, active, created_at) values
    ('c2100000-0000-4000-8000-000000000001', t, 'c2000000-0000-4000-8000-000000000001', 'vision',
     '¿Cómo es tu visión con corrección?', 'Considera lentes o lentes de contacto.', 'single_choice', 1,
     true, true, now() - interval '30 days'),
    ('c2100000-0000-4000-8000-000000000002', t, 'c2000000-0000-4000-8000-000000000001', 'chronic',
     '¿Tienes alguna condición crónica diagnosticada?', null, 'single_choice', 2,
     true, true, now() - interval '30 days'),
    ('c2100000-0000-4000-8000-000000000003', t, 'c2000000-0000-4000-8000-000000000001', 'chronic_detail',
     'Describe la condición y su tratamiento.', 'Solo se pide cuando reportas una condición.',
     'text', 3, false, true, now() - interval '30 days'),
    ('c2100000-0000-4000-8000-000000000004', t, 'c2000000-0000-4000-8000-000000000001', 'allergies',
     '¿Tienes alergias que requieran protocolo?', null, 'single_choice', 4,
     true, true, now() - interval '30 days'),
    ('c2100000-0000-4000-8000-000000000005', t, 'c2000000-0000-4000-8000-000000000001', 'weight',
     'Peso en kilogramos', 'Se usa para el expediente de medicina laboral.', 'number', 5,
     true, true, now() - interval '30 days'),
    ('c2100000-0000-4000-8000-000000000006', t, 'c2000000-0000-4000-8000-000000000001', 'notes',
     'Observaciones para medicina laboral', null, 'text', 6,
     false, true, now() - interval '30 days');

  insert into health_option (id, tenant_id, question_id, key, label, position, active) values
    ('c2200000-0000-4000-8000-000000000001', t, 'c2100000-0000-4000-8000-000000000001', 'none',
     'Veo bien sin corrección', 1, true),
    ('c2200000-0000-4000-8000-000000000002', t, 'c2100000-0000-4000-8000-000000000001', 'glasses',
     'Uso lentes', 2, true),
    ('c2200000-0000-4000-8000-000000000003', t, 'c2100000-0000-4000-8000-000000000001', 'contact',
     'Uso lentes de contacto', 3, true),
    ('c2200000-0000-4000-8000-000000000004', t, 'c2100000-0000-4000-8000-000000000002', 'none',
     'Ninguna', 1, true),
    ('c2200000-0000-4000-8000-000000000005', t, 'c2100000-0000-4000-8000-000000000002', 'hypertension',
     'Hipertensión', 2, true),
    ('c2200000-0000-4000-8000-000000000006', t, 'c2100000-0000-4000-8000-000000000002', 'diabetes',
     'Diabetes', 3, true),
    ('c2200000-0000-4000-8000-000000000007', t, 'c2100000-0000-4000-8000-000000000002', 'other',
     'Otra condición', 4, true),
    ('c2200000-0000-4000-8000-000000000008', t, 'c2100000-0000-4000-8000-000000000004', 'no',
     'No', 1, true),
    ('c2200000-0000-4000-8000-000000000009', t, 'c2100000-0000-4000-8000-000000000004', 'yes',
     'Sí', 2, true);

  insert into health_condition (id, tenant_id, question_id, parent_question_id, parent_option_id,
                                effect, created_at) values
    ('c2300000-0000-4000-8000-000000000001', t, 'c2100000-0000-4000-8000-000000000003',
     'c2100000-0000-4000-8000-000000000002', 'c2200000-0000-4000-8000-000000000005', 'required',
     now() - interval '30 days'),
    ('c2300000-0000-4000-8000-000000000002', t, 'c2100000-0000-4000-8000-000000000003',
     'c2100000-0000-4000-8000-000000000002', 'c2200000-0000-4000-8000-000000000006', 'required',
     now() - interval '30 days'),
    ('c2300000-0000-4000-8000-000000000003', t, 'c2100000-0000-4000-8000-000000000003',
     'c2100000-0000-4000-8000-000000000002', 'c2200000-0000-4000-8000-000000000007', 'required',
     now() - interval '30 days');

  insert into health_rule (id, tenant_id, key, name, question_id, option_id, procedure_key, priority,
                           alert_text, active, created_at) values
    ('c2400000-0000-4000-8000-000000000001', t, 'hipertension_seguimiento',
     'Seguimiento por hipertensión', 'c2100000-0000-4000-8000-000000000002',
     'c2200000-0000-4000-8000-000000000005', 'consulta_medica', 'high',
     'Agendar valoración con medicina laboral antes del ingreso.', true, now() - interval '30 days'),
    ('c2400000-0000-4000-8000-000000000002', t, 'alergias_protocolo',
     'Protocolo por alergias', 'c2100000-0000-4000-8000-000000000004',
     'c2200000-0000-4000-8000-000000000009', 'protocolo_alergias', 'medium',
     'Entregar el protocolo de alergias y capacitar a la persona.', true, now() - interval '30 days');

  insert into health_answer (id, tenant_id, candidate_id, questionnaire_id, question_id, option_id,
                             text_value, number_value, boolean_value, submitted_at, created_at, updated_at) values
    ('c2700000-0000-4000-8000-000000000001', t, 'f2000000-0000-4000-8000-000000000009',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000001',
     'c2200000-0000-4000-8000-000000000002', null, null, null, now() - interval '6 days',
     now() - interval '6 days', now() - interval '6 days'),
    ('c2700000-0000-4000-8000-000000000002', t, 'f2000000-0000-4000-8000-000000000009',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000002',
     'c2200000-0000-4000-8000-000000000005', null, null, null, now() - interval '6 days',
     now() - interval '6 days', now() - interval '6 days'),
    ('c2700000-0000-4000-8000-000000000003', t, 'f2000000-0000-4000-8000-000000000009',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000003',
     null, 'Hipertensión controlada con tratamiento desde 2019.', null, null, now() - interval '6 days',
     now() - interval '6 days', now() - interval '6 days'),
    ('c2700000-0000-4000-8000-000000000004', t, 'f2000000-0000-4000-8000-000000000009',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000004',
     'c2200000-0000-4000-8000-000000000009', null, null, null, now() - interval '6 days',
     now() - interval '6 days', now() - interval '6 days'),
    ('c2700000-0000-4000-8000-000000000005', t, 'f2000000-0000-4000-8000-000000000009',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000005',
     null, null, 78.30, null, now() - interval '6 days', now() - interval '6 days', now() - interval '6 days'),
    ('c2700000-0000-4000-8000-000000000006', t, 'f2000000-0000-4000-8000-000000000009',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000006',
     null, 'Sin observaciones adicionales.', null, null, now() - interval '6 days',
     now() - interval '6 days', now() - interval '6 days'),
    ('c2700000-0000-4000-8000-000000000007', t, 'f2000000-0000-4000-8000-000000000010',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000001',
     'c2200000-0000-4000-8000-000000000001', null, null, null, now() - interval '4 days',
     now() - interval '4 days', now() - interval '4 days'),
    ('c2700000-0000-4000-8000-000000000008', t, 'f2000000-0000-4000-8000-000000000010',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000002',
     'c2200000-0000-4000-8000-000000000004', null, null, null, now() - interval '4 days',
     now() - interval '4 days', now() - interval '4 days'),
    ('c2700000-0000-4000-8000-000000000009', t, 'f2000000-0000-4000-8000-000000000010',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000004',
     'c2200000-0000-4000-8000-000000000008', null, null, null, now() - interval '4 days',
     now() - interval '4 days', now() - interval '4 days'),
    ('c2700000-0000-4000-8000-000000000010', t, 'f2000000-0000-4000-8000-000000000010',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000005',
     null, null, 64.50, null, now() - interval '4 days', now() - interval '4 days', now() - interval '4 days'),
    ('c2700000-0000-4000-8000-000000000011', t, 'f2000000-0000-4000-8000-000000000008',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000001',
     'c2200000-0000-4000-8000-000000000002', null, null, null, null,
     now() - interval '1 day', now() - interval '1 day'),
    ('c2700000-0000-4000-8000-000000000012', t, 'f2000000-0000-4000-8000-000000000008',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000002',
     'c2200000-0000-4000-8000-000000000004', null, null, null, null,
     now() - interval '1 day', now() - interval '1 day'),
    ('c2700000-0000-4000-8000-000000000013', t, 'f2000000-0000-4000-8000-000000000008',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000004',
     'c2200000-0000-4000-8000-000000000008', null, null, null, null,
     now() - interval '1 day', now() - interval '1 day'),
    ('c2700000-0000-4000-8000-000000000014', t, 'f2000000-0000-4000-8000-000000000008',
     'c2000000-0000-4000-8000-000000000001', 'c2100000-0000-4000-8000-000000000005',
     null, null, 70.00, null, null, now() - interval '1 day', now() - interval '1 day');

  insert into health_procedure (id, tenant_id, candidate_id, rule_id, status, priority, notes,
                                assigned_to, opened_at, attended_at, attended_by) values
    ('c2500000-0000-4000-8000-000000000001', t, 'f2000000-0000-4000-8000-000000000009',
     'c2400000-0000-4000-8000-000000000001', 'open', 'high',
     'Pendiente de cita con medicina laboral.', rh, now() - interval '5 days', null, null),
    ('c2500000-0000-4000-8000-000000000002', t, 'f2000000-0000-4000-8000-000000000009',
     'c2400000-0000-4000-8000-000000000002', 'attended', 'medium',
     'Se entregó el protocolo de alergias y se capacitó a la persona.', rh,
     now() - interval '6 days', now() - interval '2 days', rh);

  insert into health_procedure_log (id, tenant_id, procedure_id, actor_id, action, note, occurred_at) values
    ('c2600000-0000-4000-8000-000000000001', t, 'c2500000-0000-4000-8000-000000000001', null,
     'opened', 'La respuesta al cuestionario abrió el procedimiento.', now() - interval '5 days'),
    ('c2600000-0000-4000-8000-000000000002', t, 'c2500000-0000-4000-8000-000000000001', rh,
     'assigned', 'Se canalizó a RH para agendar la cita.', now() - interval '4 days'),
    ('c2600000-0000-4000-8000-000000000003', t, 'c2500000-0000-4000-8000-000000000002', null,
     'opened', 'La respuesta al cuestionario abrió el procedimiento.', now() - interval '6 days'),
    ('c2600000-0000-4000-8000-000000000004', t, 'c2500000-0000-4000-8000-000000000002', rh,
     'assigned', 'Se canalizó a RH para el protocolo.', now() - interval '5 days'),
    ('c2600000-0000-4000-8000-000000000005', t, 'c2500000-0000-4000-8000-000000000002', rh,
     'attended', 'Capacitación de alergias completada.', now() - interval '2 days');

  insert into health_access_log (id, tenant_id, candidate_id, actor_id, purpose, occurred_at)
  values ('c2800000-0000-4000-8000-000000000001', t, 'f2000000-0000-4000-8000-000000000009', rh,
          'Revisión previa a la contratación.', now() - interval '3 days');
end
$$;

commit;
