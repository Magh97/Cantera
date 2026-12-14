-- Cantera demo tenant seed.
--
-- Refreshes ONLY the `demo` tenant: it clears that tenant's transactional rows and rebuilds a
-- curated, realistic dataset with dates relative to today. Users, roles, catalogues and settings
-- stay, so the demo keeps its administrator and its channels/stages after every run.
--
-- Safe to run repeatedly. Do not point it at a tenant with real data.
--
--   psql -v ON_ERROR_STOP=1 -f scripts/demo/seed.sql

select set_config('app.allow_health_delete', 'on', false);

do $$
declare
  t uuid;
  admin uuid;
  laura uuid;
  requester_role uuid;
  ch_fb uuid;
  ch_li uuid;
  ch_in uuid;
  st_received uuid;
  st_screening uuid;
  st_interview uuid;
  st_finalist uuid;

  unit_data uuid := gen_random_uuid();
  pos_data uuid := gen_random_uuid();
  tpl_data uuid := gen_random_uuid();
  req_vac uuid := gen_random_uuid();
  vac uuid := gen_random_uuid();

  cand_lucia uuid := gen_random_uuid();
  app_lucia uuid := gen_random_uuid();
  cand_diego uuid := gen_random_uuid();
  app_diego uuid := gen_random_uuid();
  cand_maria uuid := gen_random_uuid();
  app_maria uuid := gen_random_uuid();
  cand_sofia uuid := gen_random_uuid();
  app_sofia uuid := gen_random_uuid();
  cand_jorge uuid := gen_random_uuid();
  app_jorge uuid := gen_random_uuid();
  cand_ana uuid := gen_random_uuid();
  app_ana uuid := gen_random_uuid();

  unit_com uuid := gen_random_uuid();
  pos_com uuid := gen_random_uuid();
  tpl_com uuid := gen_random_uuid();
  req_pending uuid := gen_random_uuid();

  org uuid := gen_random_uuid();
  sub1 uuid := gen_random_uuid();
  sub2 uuid := gen_random_uuid();
begin
  select id into t from tenant where slug = 'demo';
  if t is null then
    raise exception 'Tenant demo does not exist. Provision it first with --provision --slug demo.';
  end if;

  select id into admin from user_account where tenant_id = t and email = 'demo@cantera.test';
  if admin is null then
    raise exception 'The demo administrator demo@cantera.test is missing.';
  end if;

  select id into requester_role from role where tenant_id = t and key = 'requester';
  select id into ch_fb from publication_channel where tenant_id = t and key = 'facebook';
  select id into ch_li from publication_channel where tenant_id = t and key = 'linkedin';
  select id into ch_in from publication_channel where tenant_id = t and key = 'indeed';
  select id into st_received from pipeline_stage where tenant_id = t and key = 'received';
  select id into st_screening from pipeline_stage where tenant_id = t and key = 'screening';
  select id into st_interview from pipeline_stage where tenant_id = t and key = 'interview';
  select id into st_finalist from pipeline_stage where tenant_id = t and key = 'finalist';

  -- ---------------------------------------------------------------- Reset (tenant scope)
  delete from placement where tenant_id = t;
  delete from client_submission where tenant_id = t;
  delete from client_profile where tenant_id = t;

  delete from signing_appointment where tenant_id = t;
  delete from hiring_document where tenant_id = t;
  delete from contract where tenant_id = t;
  delete from offer where tenant_id = t;
  delete from finalist where tenant_id = t;

  delete from publication_record where tenant_id = t;
  delete from vacancy_channel where tenant_id = t;
  delete from vacancy_questionnaire where tenant_id = t;
  delete from stage_transition where tenant_id = t;
  delete from screening_decision where tenant_id = t;
  delete from interview_feedback where tenant_id = t;
  delete from interview_history where tenant_id = t;
  delete from interview_panel where tenant_id = t;
  delete from interview where tenant_id = t;
  delete from application where tenant_id = t;
  delete from intake where tenant_id = t;
  delete from candidate_event where tenant_id = t;
  delete from candidate_consent where tenant_id = t;
  delete from candidate_portal_identity where tenant_id = t;
  delete from candidate_document where tenant_id = t;
  delete from candidate_profile where tenant_id = t;
  delete from health_procedure_log where tenant_id = t;
  delete from health_procedure where tenant_id = t;
  delete from health_access_log where tenant_id = t;
  delete from health_answer where tenant_id = t;
  delete from health_condition where tenant_id = t;
  delete from health_rule where tenant_id = t;
  delete from health_option where tenant_id = t;
  delete from health_question where tenant_id = t;
  delete from health_questionnaire where tenant_id = t;
  delete from candidate where tenant_id = t;
  delete from stored_file where tenant_id = t;
  delete from questionnaire_condition where tenant_id = t;
  delete from questionnaire_question where tenant_id = t;
  delete from questionnaire where tenant_id = t;
  delete from vacancy where tenant_id = t;

  delete from request_approval where tenant_id = t;
  delete from headcount_request where tenant_id = t;
  delete from request_approver where tenant_id = t;
  delete from notification_log where tenant_id = t;
  delete from in_app_notification where tenant_id = t;

  delete from job_template_document where tenant_id = t;
  delete from job_template_responsibility where tenant_id = t;
  delete from job_template_skill where tenant_id = t;
  delete from job_template where tenant_id = t;

  delete from employee where tenant_id = t;
  delete from position where tenant_id = t;
  delete from org_unit where tenant_id = t;
  delete from organization where tenant_id = t and kind = 'client';

  delete from user_role
   where tenant_id = t
     and user_id in (select id from user_account where tenant_id = t and email = 'laura.mendez@demo.test');
  delete from user_account where tenant_id = t and email = 'laura.mendez@demo.test';

  -- ---------------------------------------------------------------- Branding
  update tenant set legal_name = 'Cantera Demo', logo_key = null where id = t;

  -- Both hosts are idempotent: the provisioned one and a loopback alias for a local demo.
  insert into tenant_host (id, tenant_id, host, created_at)
  select gen_random_uuid(), t, 'demo.localhost', now()
  where not exists (select 1 from tenant_host where host = 'demo.localhost')
  on conflict (host) do nothing;

  insert into tenant_host (id, tenant_id, host, created_at)
  select gen_random_uuid(), t, '127.0.0.1', now()
  where not exists (select 1 from tenant_host where host = '127.0.0.1')
  on conflict (host) do nothing;

  -- ---------------------------------------------------------------- Requester
  insert into user_account (id, tenant_id, email, full_name, password_hash, must_change_password, active, created_at)
  select gen_random_uuid(), t, 'laura.mendez@demo.test', 'Laura Méndez', password_hash, false, true, now() - interval '60 days'
  from user_account where tenant_id = t and email = 'demo@cantera.test'
  returning id into laura;

  insert into user_role (user_id, role_id, tenant_id) values (laura, requester_role, t);

  -- ---------------------------------------------------------------- Data team and vacancy
  insert into org_unit (id, tenant_id, code, name, kind, active)
  values (unit_data, t, 'DAT', 'Datos', 'department', true);

  insert into position (id, tenant_id, unit_id, code, title, parent_position_id, single_headcount, active)
  values (pos_data, t, unit_data, 'ANA-DAT', 'Analista de Datos', null, true, true);

  insert into job_template (id, tenant_id, unit_id, position_id, name, purpose, description, salary_min, salary_max, version, active, created_by, updated_by, updated_at)
  values (tpl_data, t, unit_data, pos_data, 'Analista de Datos', 'Cubrir la plaza',
          'Construir tableros, modelos y controles de calidad del dato para el negocio.',
          30000, 40000, 1, true, admin, admin, now());

  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount, target_start_date, justification, budget_monthly, funding_source, status, approval_round, requester_id, created_at, sent_at)
  values (req_vac, t, 'new', unit_data, tpl_data, pos_data, 2, current_date + 30,
          'Dos plazas nuevas para sostener el crecimiento del área de datos y sus tableros.',
          76000, 'Presupuesto de operación', 'approved', 1, laura,
          now() - interval '20 days', now() - interval '19 days');

  insert into vacancy (id, tenant_id, request_id, template_id, template_version, template_snapshot, unit_id, position_id, openings, filled_count, visibility, status, target_date, created_at)
  values (vac, t, req_vac, tpl_data, 1,
          jsonb_build_object(
            'name', 'Analista de Datos',
            'positionTitle', 'Analista de Datos',
            'unitName', 'Datos',
            'purpose', 'Cubrir la plaza',
            'description', 'Construir tableros, modelos y controles de calidad del dato para el negocio.',
            'salaryMin', 30000,
            'salaryMax', 40000,
            'version', 1,
            'responsibilities', jsonb_build_array('Construir tableros y modelos de datos.', 'Asegurar la calidad del dato.'),
            'skills', '[]'::jsonb,
            'documents', '[]'::jsonb),
          unit_data, pos_data, 2, 0, 'external', 'open', current_date + 30, now() - interval '18 days');

  -- ---------------------------------------------------------------- Candidates and applications
  insert into candidate (id, tenant_id, full_name, email, source_channel_id, last_activity_at, created_at)
  values (cand_lucia, t, 'Lucía Mena', 'lucia.mena@demo.test', ch_fb, now() - interval '2 days', now() - interval '14 days');
  insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id, current_since, source_channel_id, status, needs_review)
  values (app_lucia, t, vac, cand_lucia, st_finalist, st_interview, now() - interval '2 days', ch_fb, 'active', false);

  insert into candidate (id, tenant_id, full_name, email, source_channel_id, last_activity_at, created_at)
  values (cand_diego, t, 'Diego Castro', 'diego.castro@demo.test', ch_fb, now() - interval '1 day', now() - interval '13 days');
  insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id, current_since, source_channel_id, status, needs_review)
  values (app_diego, t, vac, cand_diego, st_finalist, st_interview, now() - interval '1 day', ch_fb, 'active', false);

  insert into candidate (id, tenant_id, full_name, email, source_channel_id, last_activity_at, created_at)
  values (cand_maria, t, 'María Núñez', 'maria.nunez@demo.test', ch_li, now() - interval '3 days', now() - interval '11 days');
  insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id, current_since, source_channel_id, status, needs_review)
  values (app_maria, t, vac, cand_maria, st_interview, st_screening, now() - interval '3 days', ch_li, 'active', false);

  insert into candidate (id, tenant_id, full_name, email, source_channel_id, last_activity_at, created_at)
  values (cand_sofia, t, 'Sofía Vargas', 'sofia.vargas@demo.test', ch_li, now() - interval '1 day', now() - interval '6 days');
  insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id, current_since, source_channel_id, status, needs_review)
  values (app_sofia, t, vac, cand_sofia, st_received, null, now() - interval '1 day', ch_li, 'active', false);

  insert into candidate (id, tenant_id, full_name, email, source_channel_id, last_activity_at, created_at)
  values (cand_jorge, t, 'Jorge Salinas', 'jorge.salinas@demo.test', ch_in, now() - interval '2 days', now() - interval '8 days');
  insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id, current_since, source_channel_id, status, needs_review)
  values (app_jorge, t, vac, cand_jorge, st_screening, st_received, now() - interval '2 days', ch_in, 'active', false);

  insert into candidate (id, tenant_id, full_name, email, source_channel_id, last_activity_at, created_at)
  values (cand_ana, t, 'Ana Torres', 'ana.torres@demo.test', ch_in, now() - interval '4 days', now() - interval '5 days');
  insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id, current_since, source_channel_id, status, needs_review)
  values (app_ana, t, vac, cand_ana, st_received, null, now() - interval '4 days', ch_in, 'active', false);

  -- ---------------------------------------------------------------- Stage transitions (Tiempos)
  insert into stage_transition (id, tenant_id, application_id, from_stage_id, to_stage_id, actor_id, occurred_at) values
    (gen_random_uuid(), t, app_lucia, null, st_received, admin, now() - interval '14 days'),
    (gen_random_uuid(), t, app_lucia, st_received, st_screening, admin, now() - interval '11 days'),
    (gen_random_uuid(), t, app_lucia, st_screening, st_interview, admin, now() - interval '8 days'),
    (gen_random_uuid(), t, app_lucia, st_interview, st_finalist, admin, now() - interval '2 days'),
    (gen_random_uuid(), t, app_diego, null, st_received, admin, now() - interval '13 days'),
    (gen_random_uuid(), t, app_diego, st_received, st_screening, admin, now() - interval '10 days'),
    (gen_random_uuid(), t, app_diego, st_screening, st_interview, admin, now() - interval '7 days'),
    (gen_random_uuid(), t, app_diego, st_interview, st_finalist, admin, now() - interval '1 day'),
    (gen_random_uuid(), t, app_maria, null, st_received, admin, now() - interval '11 days'),
    (gen_random_uuid(), t, app_maria, st_received, st_screening, admin, now() - interval '8 days'),
    (gen_random_uuid(), t, app_maria, st_screening, st_interview, admin, now() - interval '3 days'),
    (gen_random_uuid(), t, app_sofia, null, st_received, admin, now() - interval '6 days'),
    (gen_random_uuid(), t, app_jorge, null, st_received, admin, now() - interval '8 days'),
    (gen_random_uuid(), t, app_jorge, st_received, st_screening, admin, now() - interval '2 days'),
    (gen_random_uuid(), t, app_ana, null, st_received, admin, now() - interval '5 days');

  -- ---------------------------------------------------------------- Interviews
  insert into interview (id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status, created_by, stage_id, stage_name)
  values (gen_random_uuid(), t, app_maria, now() + interval '2 days', 45, 'video',
          'https://meet.example.test/demo', 'scheduled', admin, null, 'Entrevista');

  insert into interview (id, tenant_id, application_id, scheduled_at, duration_min, mode, location, status, created_by, stage_id, stage_name, result, result_note, resulted_at, resulted_by)
  values (gen_random_uuid(), t, app_lucia, now() - interval '5 days', 45, 'video',
          'https://meet.example.test/demo', 'completed', admin, null, 'Entrevista',
          'passed', 'Cumple con el perfil y la banda salarial.', now() - interval '5 days', admin);

  -- ---------------------------------------------------------------- Client and placements
  insert into organization (id, tenant_id, code, name, legal_name, rfc, kind, parent_organization_id, active, created_at)
  values (org, t, 'norte-sur', 'Norte Sur', 'Norte Sur, S.A. de C.V.', null, 'client', null, true, now() - interval '120 days');

  insert into client_profile (id, tenant_id, organization_id, fee_percentage, contact_name, contact_email, updated_at)
  values (gen_random_uuid(), t, org, 18, 'Patricia Luna', 'patricia.luna@nortesur.test', now());

  insert into client_submission (id, tenant_id, application_id, organization_id, status, sent_by, sent_at, responded_by, responded_at, reason, created_at, updated_at)
  values (sub1, t, app_lucia, org, 'accepted', admin, now() - interval '18 days', admin, now() - interval '15 days',
          null, now() - interval '18 days', now() - interval '15 days');

  insert into client_submission (id, tenant_id, application_id, organization_id, status, sent_by, sent_at, responded_by, responded_at, reason, created_at, updated_at)
  values (sub2, t, app_diego, org, 'accepted', admin, now() - interval '40 days', admin, now() - interval '36 days',
          null, now() - interval '40 days', now() - interval '36 days');

  insert into placement (id, tenant_id, application_id, submission_id, organization_id, candidate_id, vacancy_id, start_date, salary_monthly, fee_percentage, fee_amount, fee_status, created_at)
  values (gen_random_uuid(), t, app_lucia, sub1, org, cand_lucia, vac, current_date + 20, 48000, 18, 8640, 'pending', now() - interval '2 days');

  insert into placement (id, tenant_id, application_id, submission_id, organization_id, candidate_id, vacancy_id, start_date, salary_monthly, fee_percentage, fee_amount, fee_status, created_at)
  values (gen_random_uuid(), t, app_diego, sub2, org, cand_diego, vac, current_date - 10, 36000, 18, 6480, 'paid', now() - interval '30 days');

  -- ---------------------------------------------------------------- Pending approval for the admin
  insert into org_unit (id, tenant_id, code, name, kind, active)
  values (unit_com, t, 'COM', 'Dirección Comercial', 'department', true);

  insert into position (id, tenant_id, unit_id, code, title, parent_position_id, single_headcount, active)
  values (pos_com, t, unit_com, 'GER-COM-01', 'Gerente Comercial', null, true, true);

  insert into job_template (id, tenant_id, unit_id, position_id, name, purpose, description, salary_min, salary_max, version, active, created_by, updated_by, updated_at)
  values (tpl_com, t, unit_com, pos_com, 'Gerente Comercial', 'Cubrir la plaza',
          'Liderar la relación con las cuentas de mayor facturación y el equipo comercial.',
          45000, 60000, 1, true, admin, admin, now());

  insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount, target_start_date, justification, budget_monthly, funding_source, status, approval_round, requester_id, created_at, sent_at)
  values (req_pending, t, 'new', unit_com, tpl_com, pos_com, 1, current_date + 30,
          'Nueva plaza para sostener la relación con las cuentas de mayor facturación del corredor norte.',
          52000, 'Presupuesto de operación', 'pending_approval', 1, laura,
          now() - interval '4 days', now() - interval '4 days');

  insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
  values (gen_random_uuid(), t, req_pending, 1, 1, 'approved', null, null, 'automatic', now() - interval '4 days');

  -- The unit names the administrator as its fixed approver, so the request waits at level 2 on them.
  insert into request_approver (id, tenant_id, organization_id, unit_id, level, user_id, active, created_at)
  values (gen_random_uuid(), t, null, unit_com, 1, admin, true, now() - interval '5 days');

  -- ---------------------------------------------------------------- Health and portal
  -- The same published questionnaire the development flow uses, with two submitted records and
  -- one draft so the dashboard shows both states. IDs are demo-specific: the dev tenant may hold
  -- its own questionnaire in the same database, and the primary keys are global.
  insert into health_questionnaire (id, tenant_id, version, status, published_at, published_by, created_at)
  values ('d1000000-0000-4000-8000-000000000001', t, 1, 'published', now() - interval '10 days',
          admin, now() - interval '11 days');

  insert into health_question (id, tenant_id, questionnaire_id, key, text, help_text, kind, position,
                               required, active, created_at) values
    ('d1100000-0000-4000-8000-000000000001', t, 'd1000000-0000-4000-8000-000000000001', 'vision',
     '¿Cómo es tu visión con corrección?', 'Considera lentes o lentes de contacto.', 'single_choice', 1,
     true, true, now() - interval '10 days'),
    ('d1100000-0000-4000-8000-000000000002', t, 'd1000000-0000-4000-8000-000000000001', 'chronic',
     '¿Tienes alguna condición crónica diagnosticada?', null, 'single_choice', 2,
     true, true, now() - interval '10 days'),
    ('d1100000-0000-4000-8000-000000000003', t, 'd1000000-0000-4000-8000-000000000001', 'chronic_detail',
     'Describe la condición y su tratamiento.', 'Solo se pide cuando reportas una condición.',
     'text', 3, false, true, now() - interval '10 days'),
    ('d1100000-0000-4000-8000-000000000004', t, 'd1000000-0000-4000-8000-000000000001', 'allergies',
     '¿Tienes alergias que requieran protocolo?', null, 'single_choice', 4,
     true, true, now() - interval '10 days'),
    ('d1100000-0000-4000-8000-000000000005', t, 'd1000000-0000-4000-8000-000000000001', 'weight',
     'Peso en kilogramos', 'Se usa para el expediente de medicina laboral.', 'number', 5,
     true, true, now() - interval '10 days'),
    ('d1100000-0000-4000-8000-000000000006', t, 'd1000000-0000-4000-8000-000000000001', 'notes',
     'Observaciones para medicina laboral', null, 'text', 6,
     false, true, now() - interval '10 days');

  insert into health_option (id, tenant_id, question_id, key, label, position, active) values
    ('d1200000-0000-4000-8000-000000000001', t, 'd1100000-0000-4000-8000-000000000001', 'none',
     'Veo bien sin corrección', 1, true),
    ('d1200000-0000-4000-8000-000000000002', t, 'd1100000-0000-4000-8000-000000000001', 'glasses',
     'Uso lentes', 2, true),
    ('d1200000-0000-4000-8000-000000000003', t, 'd1100000-0000-4000-8000-000000000001', 'contact',
     'Uso lentes de contacto', 3, true),
    ('d1200000-0000-4000-8000-000000000004', t, 'd1100000-0000-4000-8000-000000000002', 'none',
     'Ninguna', 1, true),
    ('d1200000-0000-4000-8000-000000000005', t, 'd1100000-0000-4000-8000-000000000002', 'hypertension',
     'Hipertensión', 2, true),
    ('d1200000-0000-4000-8000-000000000006', t, 'd1100000-0000-4000-8000-000000000002', 'diabetes',
     'Diabetes', 3, true),
    ('d1200000-0000-4000-8000-000000000007', t, 'd1100000-0000-4000-8000-000000000002', 'other',
     'Otra condición', 4, true),
    ('d1200000-0000-4000-8000-000000000008', t, 'd1100000-0000-4000-8000-000000000004', 'no',
     'No', 1, true),
    ('d1200000-0000-4000-8000-000000000009', t, 'd1100000-0000-4000-8000-000000000004', 'yes',
     'Sí', 2, true);

  insert into health_condition (id, tenant_id, question_id, parent_question_id, parent_option_id,
                                effect, created_at) values
    ('d1300000-0000-4000-8000-000000000001', t, 'd1100000-0000-4000-8000-000000000003',
     'd1100000-0000-4000-8000-000000000002', 'd1200000-0000-4000-8000-000000000005', 'required',
     now() - interval '10 days'),
    ('d1300000-0000-4000-8000-000000000002', t, 'd1100000-0000-4000-8000-000000000003',
     'd1100000-0000-4000-8000-000000000002', 'd1200000-0000-4000-8000-000000000006', 'required',
     now() - interval '10 days'),
    ('d1300000-0000-4000-8000-000000000003', t, 'd1100000-0000-4000-8000-000000000003',
     'd1100000-0000-4000-8000-000000000002', 'd1200000-0000-4000-8000-000000000007', 'required',
     now() - interval '10 days');

  insert into health_rule (id, tenant_id, key, name, question_id, option_id, procedure_key, priority,
                           alert_text, active, created_at) values
    ('d1400000-0000-4000-8000-000000000001', t, 'hipertension_seguimiento',
     'Seguimiento por hipertensión', 'd1100000-0000-4000-8000-000000000002',
     'd1200000-0000-4000-8000-000000000005', 'consulta_medica', 'high',
     'Agendar valoración con medicina laboral antes del ingreso.', true, now() - interval '10 days'),
    ('d1400000-0000-4000-8000-000000000002', t, 'alergias_protocolo',
     'Protocolo por alergias', 'd1100000-0000-4000-8000-000000000004',
     'd1200000-0000-4000-8000-000000000009', 'protocolo_alergias', 'medium',
     'Entregar el protocolo de alergias y capacitar a la persona.', true, now() - interval '10 days');

  insert into health_answer (id, tenant_id, candidate_id, questionnaire_id, question_id, option_id,
                             text_value, number_value, boolean_value, submitted_at, created_at, updated_at) values
    ('d1700000-0000-4000-8000-000000000001', t, cand_lucia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000001',
     'd1200000-0000-4000-8000-000000000002', null, null, null, now() - interval '3 days',
     now() - interval '3 days', now() - interval '3 days'),
    ('d1700000-0000-4000-8000-000000000002', t, cand_lucia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000002',
     'd1200000-0000-4000-8000-000000000005', null, null, null, now() - interval '3 days',
     now() - interval '3 days', now() - interval '3 days'),
    ('d1700000-0000-4000-8000-000000000003', t, cand_lucia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000003',
     null, 'Hipertensión controlada con tratamiento desde 2019.', null, null, now() - interval '3 days',
     now() - interval '3 days', now() - interval '3 days'),
    ('d1700000-0000-4000-8000-000000000004', t, cand_lucia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000004',
     'd1200000-0000-4000-8000-000000000009', null, null, null, now() - interval '3 days',
     now() - interval '3 days', now() - interval '3 days'),
    ('d1700000-0000-4000-8000-000000000005', t, cand_lucia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000005',
     null, null, 62.50, null, now() - interval '3 days', now() - interval '3 days', now() - interval '3 days'),
    ('d1700000-0000-4000-8000-000000000006', t, cand_lucia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000006',
     null, 'Sin observaciones adicionales.', null, null, now() - interval '3 days',
     now() - interval '3 days', now() - interval '3 days'),
    ('d1700000-0000-4000-8000-000000000007', t, cand_diego,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000001',
     'd1200000-0000-4000-8000-000000000001', null, null, null, now() - interval '4 days',
     now() - interval '4 days', now() - interval '4 days'),
    ('d1700000-0000-4000-8000-000000000008', t, cand_diego,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000002',
     'd1200000-0000-4000-8000-000000000004', null, null, null, now() - interval '4 days',
     now() - interval '4 days', now() - interval '4 days'),
    ('d1700000-0000-4000-8000-000000000009', t, cand_diego,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000004',
     'd1200000-0000-4000-8000-000000000008', null, null, null, now() - interval '4 days',
     now() - interval '4 days', now() - interval '4 days'),
    ('d1700000-0000-4000-8000-000000000010', t, cand_diego,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000005',
     null, null, 78.00, null, now() - interval '4 days', now() - interval '4 days', now() - interval '4 days'),
    ('d1700000-0000-4000-8000-000000000011', t, cand_sofia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000001',
     'd1200000-0000-4000-8000-000000000002', null, null, null, null,
     now() - interval '1 day', now() - interval '1 day'),
    ('d1700000-0000-4000-8000-000000000012', t, cand_sofia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000002',
     'd1200000-0000-4000-8000-000000000004', null, null, null, null,
     now() - interval '1 day', now() - interval '1 day'),
    ('d1700000-0000-4000-8000-000000000013', t, cand_sofia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000004',
     'd1200000-0000-4000-8000-000000000008', null, null, null, null,
     now() - interval '1 day', now() - interval '1 day'),
    ('d1700000-0000-4000-8000-000000000014', t, cand_sofia,
     'd1000000-0000-4000-8000-000000000001', 'd1100000-0000-4000-8000-000000000005',
     null, null, 58.00, null, null, now() - interval '1 day', now() - interval '1 day');

  insert into health_procedure (id, tenant_id, candidate_id, rule_id, status, priority, notes,
                                assigned_to, opened_at, attended_at, attended_by) values
    ('d1500000-0000-4000-8000-000000000001', t, cand_lucia,
     'd1400000-0000-4000-8000-000000000001', 'open', 'high',
     'Pendiente de cita con medicina laboral.', admin, now() - interval '3 days', null, null),
    ('d1500000-0000-4000-8000-000000000002', t, cand_lucia,
     'd1400000-0000-4000-8000-000000000002', 'attended', 'medium',
     'Se entregó el protocolo de alergias y se capacitó a la persona.', admin,
     now() - interval '4 days', now() - interval '1 day', admin);

  insert into health_procedure_log (id, tenant_id, procedure_id, actor_id, action, note, occurred_at) values
    ('d1600000-0000-4000-8000-000000000001', t, 'd1500000-0000-4000-8000-000000000001', null,
     'opened', 'La respuesta al cuestionario abrió el procedimiento.', now() - interval '3 days'),
    ('d1600000-0000-4000-8000-000000000002', t, 'd1500000-0000-4000-8000-000000000001', admin,
     'assigned', 'Se canalizó a RH para agendar la cita.', now() - interval '2 days'),
    ('d1600000-0000-4000-8000-000000000003', t, 'd1500000-0000-4000-8000-000000000002', null,
     'opened', 'La respuesta al cuestionario abrió el procedimiento.', now() - interval '4 days'),
    ('d1600000-0000-4000-8000-000000000004', t, 'd1500000-0000-4000-8000-000000000002', admin,
     'assigned', 'Se canalizó a RH para el protocolo.', now() - interval '3 days'),
    ('d1600000-0000-4000-8000-000000000005', t, 'd1500000-0000-4000-8000-000000000002', admin,
     'attended', 'Capacitación de alergias completada.', now() - interval '1 day');

  insert into health_access_log (id, tenant_id, candidate_id, actor_id, purpose, occurred_at)
  values ('d1800000-0000-4000-8000-000000000001', t, cand_lucia, admin,
          'Revisión previa a la contratación.', now() - interval '2 days');

  -- A portal link per candidate. The CURP hash stays null until the candidate's first access
  -- enrolls it; that keeps the demo seed free of the application's encryption keys.
  insert into candidate_portal_identity (id, tenant_id, candidate_id, access_id, curp_hash,
                                         expires_at, attempts, locked_until, last_access_at,
                                         created_at, updated_at) values
    ('d1900000-0000-4000-8000-000000000001', t, cand_lucia,
     'd2000000-0000-4000-8000-000000000001', null, now() + interval '30 days', 0, null, null, now(), now()),
    ('d1900000-0000-4000-8000-000000000002', t, cand_diego,
     'd2000000-0000-4000-8000-000000000002', null, now() + interval '30 days', 0, null, null, now(), now());
end
$$;
