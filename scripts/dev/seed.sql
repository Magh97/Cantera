-- Cantera development seed for one tenant (default `acme`).
--
-- Rebuilds the tenant's org chart, catalogues and the transactional rows that make the screens
-- legible: 18 organizational units, 60 seats, 20 job templates, 20 hiring document types (6
-- builtin + 14 custom), 7 publication channels, 35 publications across 13 vacancies, 5
-- questionnaires, 3 contract templates, 55 employees and the approver chain.
--
-- The administrator and the six roles are left alone; the seed users it creates are removed and
-- recreated. It clears the tenant's rows, so never point it at a tenant with real data.
--
--   psql -v ON_ERROR_STOP=1 -v slug=acme -f scripts/dev/seed.sql
--
-- The wrapper scripts/dev/seed.ps1 runs it inside the compose database.

\set ON_ERROR_STOP on

-- psql does not substitute :'slug' inside the dollar-quoted body, so the name travels through a
-- session setting that the block reads.
select set_config('cantera.seed_slug', :'slug', false);

-- The consultation log is append-only; the reset below is the one place that removes it.
select set_config('app.allow_health_delete', 'on', false);

do $$
declare
  v_slug text := current_setting('cantera.seed_slug');
  t uuid;
  admin uuid;
  requester_user uuid;

  -- Salary band and copy per job template, index-aligned with titles/codes.
  titles text[] := array[
    'Director General', 'Gerente de Tecnología', 'Gerente Comercial',
    'Gerente de Operaciones', 'Gerente de Personas', 'Gerente de Finanzas',
    'Desarrollador Senior', 'Desarrollador Junior', 'Ingeniero de Calidad',
    'Analista de Datos', 'Ingeniero de Infraestructura', 'Ejecutivo de Ventas',
    'Especialista en Marketing', 'Líder de Proyecto', 'Técnico de Soporte',
    'Especialista en Reclutamiento', 'Analista de Nómina', 'Contador',
    'Analista de Tesorería', 'Asistente Ejecutivo'];

  codes text[] := array[
    'DIR-GEN', 'GER-TEC', 'GER-COM', 'GER-OPE', 'GER-PEO', 'GER-FIN',
    'DEV-SR', 'DEV-JR', 'QA-ING', 'DAT-ANA', 'SRE-INF', 'VEN-EJE',
    'MKT-ESP', 'PMO-LID', 'SOP-TEC', 'REC-ESP', 'ADM-NOM', 'CON-CTB',
    'TES-ANA', 'SEC-ASI'];

  unit_codes text[] := array[
    'DIR', 'TEC', 'COM', 'OPE', 'PEO', 'FIN',
    'DEV', 'DEV', 'QA', 'DAT', 'INF', 'VEN',
    'MKT', 'ENT', 'SOP', 'REC', 'ADM', 'CON',
    'TES', 'DIR'];

  families text[] := array[
    'dir', 'tech', 'com', 'ops', 'people', 'fin',
    'tech', 'tech', 'tech', 'tech', 'tech', 'com',
    'com', 'ops', 'ops', 'people', 'people', 'fin',
    'fin', 'dir'];

  sal_min numeric[] := array[
    90000, 70000, 65000, 65000, 60000, 65000,
    45000, 22000, 30000, 32000, 40000, 25000,
    26000, 40000, 18000, 22000, 20000, 28000,
    26000, 18000];

  sal_max numeric[] := array[
    140000, 100000, 95000, 95000, 90000, 95000,
    65000, 32000, 45000, 48000, 58000, 40000,
    38000, 60000, 26000, 32000, 30000, 40000,
    38000, 26000];

  purposes text[] := array[
    'Conducir la empresa y responder ante el consejo por su operación y su crecimiento.',
    'Dirigir la estrategia tecnológica, la arquitectura y la entrega de software.',
    'Sostener y hacer crecer la cartera de clientes y el ingreso recurrente.',
    'Asegurar la entrega de los proyectos y la calidad del servicio al cliente.',
    'Cuidar la atracción, el desarrollo y la administración del personal.',
    'Administrar el presupuesto, la contabilidad y el cumplimiento fiscal.',
    'Construir y mantener los servicios que sostienen la operación del negocio.',
    'Aprender el dominio y entregar incrementos con acompañamiento del equipo senior.',
    'Proteger la calidad de las entregas con pruebas, criterios y automatización.',
    'Convertir los datos de operación en tableros, modelos y decisiones.',
    'Operar la plataforma, la red y el despliegue continuo con disponibilidad.',
    'Abrir oportunidades, calificar prospectos y cerrar cuentas nuevas.',
    'Posicionar la marca y generar demanda con campañas y contenido.',
    'Coordinar alcance, calendario y riesgos de los proyectos entregados.',
    'Atender las incidencias de primer nivel y documentar la solución.',
    'Cubrir las vacantes con candidatos evaluados y tiempos previsibles.',
    'Procesar la nómina, las altas y las bajas con exactitud.',
    'Mantener la contabilidad al día y los estados financieros confiables.',
    'Controlar el flujo de efectivo, los pagos y la conciliación bancaria.',
    'Asistir a la dirección con agenda, comunicación y seguimiento de acuerdos.'];

  descriptions text[] := array[
    'Reporta al consejo. Define objetivos, presupuesto y estructura de la organización.',
    'Reporta a la Dirección General. Lidera a los coordinadores de desarrollo, calidad, infraestructura y datos.',
    'Reporta a la Dirección General. Lidera las áreas de ventas y marketing.',
    'Reporta a la Dirección General. Lidera las áreas de entrega de proyectos y soporte.',
    'Reporta a la Dirección General. Lidera reclutamiento y administración de personal.',
    'Reporta a la Dirección General. Lidera contabilidad y tesorería.',
    'Diseña, implementa y revisa servicios en .NET y React, con pruebas y revisión de código.',
    'Implementa tareas acotadas con revisión de un senior y avanza en el dominio del producto.',
    'Define el plan de pruebas, automatiza la regresión y da seguimiento a los defectos.',
    'Modela datos, construye consultas y mantiene los tableros de operación y reclutamiento.',
    'Administra contenedores, base de datos y despliegues, con respaldo y monitoreo.',
    'Prospecta cuentas, presenta la propuesta y negocia el cierre con el gerente comercial.',
    'Planea campañas, produce contenido y mide la conversión de los canales digitales.',
    'Alinea al equipo del proyecto, administra el calendario y comunica el avance.',
    'Resuelve incidencias de primer nivel y escala las que requieren desarrollo.',
    'Publica vacantes, filtra candidatos y coordina entrevistas con los gerentes.',
    'Calcula nómina, prestaciones y finiquitos, y mantiene el expediente del personal.',
    'Registra pólizas, concilia cuentas y prepara la información para la declaración.',
    'Programa pagos, concilia movimientos y controla los vencimientos de tesorería.',
    'Coordina la agenda de la dirección, las juntas y el seguimiento de los acuerdos.'];

  generic_titles text[] := array['Analista', 'Asistente', 'Especialista', 'Consultor'];

  first_names text[] := array[
    'Ana', 'Luis', 'María', 'Jorge', 'Sofía', 'Diego', 'Lucía', 'Carlos',
    'Patricia', 'Héctor', 'Gabriela', 'Raúl', 'Verónica', 'Andrés', 'Claudia',
    'Fernando', 'Adriana', 'Ricardo', 'Mónica', 'Sergio', 'Daniela', 'Pablo',
    'Elena', 'Miguel'];

  last_names text[] := array[
    'García', 'Hernández', 'Martínez', 'López', 'González', 'Pérez', 'Rodríguez',
    'Sánchez', 'Ramírez', 'Torres', 'Flores', 'Rivera', 'Gómez', 'Díaz',
    'Cruz', 'Morales', 'Ortiz', 'Gutiérrez', 'Chávez', 'Ramos', 'Vargas',
    'Castillo', 'Jiménez', 'Mendoza'];

  candidate_names text[] := array[
    'Laura Méndez', 'Diego Castro', 'María Núñez', 'Sofía Vargas', 'Jorge Salinas',
    'Ana Torres', 'Ricardo Beltrán', 'Paula Esquivel', 'Emilio Zavala', 'Renata Ochoa',
    'Iván Pardo', 'Camila Serrano', 'Tomás Aguilar', 'Valeria Ríos', 'Bruno Cáceres',
    'Ximena Duarte', 'Nicolás Ferrer', 'Regina Solís'];

  stage_steps int[] := array[1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 4, 4, 4, 5, 5, 6, 6];

  doc_keys text[];
  family text;
  unit_name text;
  pos_id uuid;
  tpl_id uuid;
  i int;
  k int;
  s int;
  ch_key text;
  channels text[];
  ch_id uuid;
  pt_id uuid;
  ch_name text;
  vc_seq int := 0;
  pub_seq int := 0;
  stage_ids uuid[];
  cand_id uuid;
  app_id uuid;
  v_id uuid;
  v_unit uuid;
  v_status text;
  emp_unit int;
  emp_pos uuid;
  emp_name text;
  emp_mail text;
  emp_hire date;
  doc_id uuid;
  q_general uuid := 'b1000000-0000-4000-8000-000000000001';
  q_dev uuid := 'b1000000-0000-4000-8000-000000000002';
  q_dat uuid := 'b1000000-0000-4000-8000-000000000003';
  q_ven uuid := 'b1000000-0000-4000-8000-000000000004';
  q_qa uuid := 'b1000000-0000-4000-8000-000000000005';
  req_id uuid;
  req_status text;
begin
  select id into t from tenant where slug = v_slug;
  if t is null then
    raise exception 'Tenant "%" does not exist. Provision it first with --provision --slug %.', v_slug, v_slug;
  end if;

  select id into admin from user_account where tenant_id = t and email = 'admin@acme.test';
  if admin is null then
    raise exception 'The administrator admin@acme.test is missing from tenant "%".', v_slug;
  end if;

  -- The reset below removes every tenant row this seed owns; the administrator and the roles stay.

  -- ------------------------------------------------------------------ Reset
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

  delete from request_assignment where tenant_id = t;
  delete from request_approval where tenant_id = t;
  delete from headcount_request where tenant_id = t;
  delete from request_approver where tenant_id = t;
  delete from in_app_notification where tenant_id = t;
  delete from notification_log where tenant_id = t;
  delete from notification_event where tenant_id = t;
  delete from oidc_login where tenant_id = t;
  delete from organization_membership where tenant_id = t;

  delete from job_template_document where tenant_id = t;
  delete from job_template_responsibility where tenant_id = t;
  delete from job_template_skill where tenant_id = t;
  delete from job_template where tenant_id = t;

  delete from employee where tenant_id = t;
  delete from position where tenant_id = t;
  delete from org_unit where tenant_id = t;
  delete from organization where tenant_id = t;

  delete from contract_template where tenant_id = t;
  delete from publication_template where tenant_id = t;
  delete from publication_channel where tenant_id = t and is_builtin = false;
  delete from document_type where tenant_id = t and is_builtin = false;

  delete from refresh_token
   where user_id in (select id from user_account where tenant_id = t and email <> 'admin@acme.test');
  delete from user_invitation
   where tenant_id = t and lower(email) <> 'admin@acme.test';
  delete from user_role
   where tenant_id = t
     and user_id in (select id from user_account where tenant_id = t and email <> 'admin@acme.test');
  delete from user_account where tenant_id = t and email <> 'admin@acme.test';

  -- ------------------------------------------------------------- Organization
  update tenant
     set legal_name = 'Empresa de Desarrollo, S.A. de C.V.',
         rfc = 'EDE250101AB1',
         address = 'Av. Innovación 1200, Col. Centro, Monterrey, N.L.',
         phone = '+52 81 8000 1200'
   where id = t;

  insert into tenant_setting (tenant_id) values (t)
  on conflict (tenant_id) do nothing;

  insert into organization (id, tenant_id, code, name, legal_name, rfc, kind, parent_organization_id, active, created_at)
  values ('0f000000-0000-4000-8000-000000000001', t, 'ED', 'Empresa de Desarrollo',
          'Empresa de Desarrollo, S.A. de C.V.', 'EDE250101AB1', 'internal', null, true, now() - interval '400 days');

  -- --------------------------------------------------------------- Unit tree
  insert into org_unit (id, tenant_id, code, name, parent_id, active, kind, organization_id) values
    (('10000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid,  t, 'DIR', 'Dirección General',       null, true, 'direction',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid,  t, 'TEC', 'Tecnología',              ('10000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, true, 'department',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid,  t, 'COM', 'Comercial',               ('10000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, true, 'department',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('4', 12, '0'))::uuid,  t, 'OPE', 'Operaciones',             ('10000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, true, 'department',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('5', 12, '0'))::uuid,  t, 'PEO', 'Personas',                ('10000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, true, 'department',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('6', 12, '0'))::uuid,  t, 'FIN', 'Finanzas',                ('10000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, true, 'department',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('7', 12, '0'))::uuid,  t, 'DEV', 'Desarrollo de Software',  ('10000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('8', 12, '0'))::uuid,  t, 'QA',  'Calidad y Pruebas',       ('10000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('9', 12, '0'))::uuid,  t, 'INF', 'Infraestructura y Cloud', ('10000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('10', 12, '0'))::uuid, t, 'DAT', 'Datos y Analítica',       ('10000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('11', 12, '0'))::uuid, t, 'VEN', 'Ventas',                  ('10000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('12', 12, '0'))::uuid, t, 'MKT', 'Marketing',               ('10000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('13', 12, '0'))::uuid, t, 'ENT', 'Entrega de Proyectos',    ('10000000-0000-4000-8000-' || lpad('4', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('14', 12, '0'))::uuid, t, 'SOP', 'Soporte',                 ('10000000-0000-4000-8000-' || lpad('4', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('15', 12, '0'))::uuid, t, 'REC', 'Reclutamiento',           ('10000000-0000-4000-8000-' || lpad('5', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('16', 12, '0'))::uuid, t, 'ADM', 'Administración de Personal', ('10000000-0000-4000-8000-' || lpad('5', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('17', 12, '0'))::uuid, t, 'CON', 'Contabilidad',            ('10000000-0000-4000-8000-' || lpad('6', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001'),
    (('10000000-0000-4000-8000-' || lpad('18', 12, '0'))::uuid, t, 'TES', 'Tesorería',               ('10000000-0000-4000-8000-' || lpad('6', 12, '0'))::uuid, true, 'area',
     '0f000000-0000-4000-8000-000000000001');

  -- ------------------------------------------------------------ Document types
  insert into document_type (id, tenant_id, key, name, is_builtin, retain_with_candidate, active) values
    (('40000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid,  t, 'acta_nacimiento',            'Acta de nacimiento',                 false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid,  t, 'curp_constancia',            'Constancia de CURP',                 false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid,  t, 'comprobante_estudios',       'Comprobante de estudios',            false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('4', 12, '0'))::uuid,  t, 'certificado_medico',         'Certificado médico',                 false, false, true),
    (('40000000-0000-4000-8000-' || lpad('5', 12, '0'))::uuid,  t, 'carta_recomendacion',        'Carta de recomendación',             false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('6', 12, '0'))::uuid,  t, 'carta_confidencialidad',     'Carta de confidencialidad',          false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('7', 12, '0'))::uuid,  t, 'carta_oferta_firmada',       'Carta oferta firmada',               false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('8', 12, '0'))::uuid,  t, 'contrato_firmado',           'Contrato firmado',                   false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('9', 12, '0'))::uuid,  t, 'licencia_conducir',          'Licencia de conducir',               false, false, true),
    (('40000000-0000-4000-8000-' || lpad('10', 12, '0'))::uuid, t, 'certificado_tecnico',        'Certificación técnica',              false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('11', 12, '0'))::uuid, t, 'constancia_no_antecedentes', 'Constancia de no antecedentes',      false, false, true),
    (('40000000-0000-4000-8000-' || lpad('12', 12, '0'))::uuid, t, 'fotografia_reciente',        'Fotografía reciente',                false, false, true),
    (('40000000-0000-4000-8000-' || lpad('13', 12, '0'))::uuid, t, 'referencias_laborales',      'Referencias laborales',              false, true,  true),
    (('40000000-0000-4000-8000-' || lpad('14', 12, '0'))::uuid, t, 'cartilla_militar',           'Cartilla militar',                   false, false, true);

  -- ------------------------------------------------------------- Job templates
  for i in 1..20 loop
    select id into v_unit from org_unit where tenant_id = t and code = unit_codes[i];

    pos_id := ('20000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;
    tpl_id := ('30000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;

    -- The thirteen template seats that carry a vacancy are multi-seat roles (developers, analysts,
    -- sales), so a hire can join the seeded holder instead of tripping the single-headcount guard.
    insert into position (id, tenant_id, unit_id, code, title, parent_position_id, single_headcount, active)
    values (pos_id, t, v_unit, codes[i], titles[i], null, (i < 7 or i > 19), true);

    insert into job_template (id, tenant_id, unit_id, position_id, name, purpose, description,
                              salary_min, salary_max, version, active, created_by, updated_by, updated_at)
    values (tpl_id, t, v_unit, pos_id, titles[i], purposes[i], descriptions[i],
            sal_min[i], sal_max[i], 1, true, admin, admin, now() - interval '120 days');

    -- Two interview stages per template, so scheduling has a stage to name.
    insert into interview_stage (id, tenant_id, template_id, key, name, position, required, active,
                                 created_at, evaluator_level)
    values
      (('31000000-0000-4000-8000-' || lpad((i * 10 + 1)::text, 12, '0'))::uuid, t, tpl_id,
       'tecnica', 'Entrevista técnica', 1, true, true, now() - interval '120 days', 1),
      (('31000000-0000-4000-8000-' || lpad((i * 10 + 2)::text, 12, '0'))::uuid, t, tpl_id,
       'gerente', 'Entrevista con el gerente', 2, true, true, now() - interval '120 days', 2);

    -- Skills and responsibilities follow the family, so the copy is plausible per role.
    family := families[i];

    insert into job_template_skill (id, tenant_id, template_id, name, required)
    select gen_random_uuid(), t, tpl_id, skill, (row_number() over () <= 2)
      from unnest(case family
        when 'tech' then array['SQL', 'Git', 'Docker', 'Pruebas automatizadas']
        when 'com' then array['Negociación', 'CRM', 'Prospección', 'Presentaciones']
        when 'ops' then array['Gestión de proyectos', 'Scrum', 'Documentación', 'Indicadores']
        when 'people' then array['Entrevistas por competencias', 'Nómina', 'Legislación laboral', 'Excel']
        when 'fin' then array['Contabilidad', 'Excel avanzado', 'Normativa fiscal', 'Conciliación']
        else array['Liderazgo', 'Planeación estratégica', 'Presupuesto', 'Comunicación']
      end) as skill;

    insert into job_template_responsibility (id, tenant_id, template_id, position, text)
    select gen_random_uuid(), t, tpl_id, (row_number() over ())::smallint, text
      from unnest(case family
        when 'tech' then array[
          'Cumplir los criterios de aceptación con pruebas y revisión de código.',
          'Documentar las decisiones y mantener el servicio observable.',
          'Participar en la revisión de la arquitectura y del backlog.']
        when 'com' then array[
          'Cumplir la meta mensual de oportunidades calificadas.',
          'Mantener el CRM con la etapa y la siguiente acción de cada cuenta.',
          'Preparar y presentar la propuesta al cliente.']
        when 'ops' then array[
          'Entregar el proyecto dentro del alcance, el calendario y el presupuesto.',
          'Reportar el avance y los riesgos en la junta semanal.',
          'Cerrar la entrega con la aceptación del cliente.']
        when 'people' then array[
          'Mantener el expediente y los procesos del personal al día.',
          'Atender las solicitudes del personal dentro del SLA.',
          'Reportar los indicadores de rotación y ausentismo.']
        when 'fin' then array[
          'Entregar la información financiera en la fecha comprometida.',
          'Cumplir con las obligaciones fiscales y los controles internos.',
          'Explicar las variaciones del periodo al responsable del área.']
        else array[
          'Definir y dar seguimiento a los objetivos del área.',
          'Administrar el presupuesto y el equipo a su cargo.',
          'Reportar resultados y riesgos a la dirección.']
      end) as text;

    -- The document checklist varies by family, and the same type is not always required.
    doc_keys := case family
      when 'tech' then array['identification', 'degree', 'address_proof', 'background_check', 'tax_certificate', 'certificado_tecnico', 'carta_confidencialidad']
      when 'com' then array['identification', 'degree', 'address_proof', 'carta_recomendacion', 'licencia_conducir', 'constancia_no_antecedentes']
      when 'ops' then array['identification', 'address_proof', 'certificado_medico', 'constancia_no_antecedentes', 'referencias_laborales']
      when 'people' then array['identification', 'degree', 'tax_certificate', 'acta_nacimiento', 'carta_confidencialidad']
      when 'fin' then array['identification', 'degree', 'tax_certificate', 'acta_nacimiento', 'carta_oferta_firmada']
      else array['identification', 'degree', 'carta_confidencialidad', 'carta_oferta_firmada', 'contrato_firmado']
    end;

    for k in 1..coalesce(array_length(doc_keys, 1), 0) loop
      select id into doc_id from document_type where tenant_id = t and key = doc_keys[k];
      if doc_id is not null then
        insert into job_template_document (template_id, document_type_id, tenant_id, required)
        values (tpl_id, doc_id, t, k <= 3);
      end if;
    end loop;

    v_unit := null;
  end loop;

  -- ------------------------------------------------ Positions without template
  -- Twelve area coordinators and twenty-eight seats, so the org chart has people beyond the
  -- twenty template seats. All are single-headcount chairs.
  for i in 21..32 loop
    v_unit := ('10000000-0000-4000-8000-' || lpad((i - 14)::text, 12, '0'))::uuid;
    select name into unit_name from org_unit where id = v_unit;

    insert into position (id, tenant_id, unit_id, code, title, parent_position_id, single_headcount, active)
    values (('20000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid, t, v_unit,
            'COO-' || (select code from org_unit where id = v_unit),
            'Coordinador de ' || unit_name, null, true, true);
  end loop;

  for i in 33..60 loop
    v_unit := ('10000000-0000-4000-8000-' || lpad((7 + ((i - 33) % 12))::text, 12, '0'))::uuid;
    select name into unit_name from org_unit where id = v_unit;

    insert into position (id, tenant_id, unit_id, code, title, parent_position_id, single_headcount, active)
    values (('20000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid, t, v_unit,
            'OPS-' || lpad((i - 32)::text, 3, '0'),
            generic_titles[((i - 33) % 4) + 1] || ' de ' || unit_name, null, true, true);
  end loop;

  -- ----------------------------------------------------------------- Channels
  insert into publication_channel (id, tenant_id, key, name, is_builtin, active) values
    (('50000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, t, 'computrabajo',      'Computrabajo',          false, true),
    (('50000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid, t, 'occ_mundial',       'OCC Mundial',           false, true),
    (('50000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid, t, 'bolsa_universitaria', 'Bolsa universitaria', false, true);

  insert into publication_template (id, tenant_id, channel_id, name, title_pattern, body_template,
                                    character_limit, required_fields, active)
  select ('60000000-0000-4000-8000-' || lpad(c.n::text, 12, '0'))::uuid,
         t, c.id,
         'Plantilla ' || c.name,
         '{puesto} | Empresa de Desarrollo',
         'Buscamos {puesto} para {unidad}. {descripcion} Banda salarial: {banda}. Postúlate y comparte tu CV.',
         case c.key
           when 'linkedin' then 3000
           when 'indeed' then 10000
           when 'facebook' then 5000
           when 'computrabajo' then 8000
           when 'occ_mundial' then 6000
           when 'bolsa_universitaria' then 4000
           else 5000
         end,
         '["puesto", "descripcion", "banda"]'::jsonb,
         true
    from (select ch.*, row_number() over (order by ch.key) as n
            from publication_channel ch
           where ch.tenant_id = t) c;

  -- ------------------------------------------------------------------ Users
  -- All share the administrator's password hash: Cantera.2026!
  insert into user_account (id, tenant_id, email, full_name, password_hash, must_change_password, active, created_at)
  select ('e1000000-0000-4000-8000-' || lpad(v.n::text, 12, '0'))::uuid, t, v.email, v.full_name,
         admin_user.password_hash, false, true, now() - interval '90 days'
    from (values
      (1, 'reclutador@acme.test',          'Rebeca Ortiz'),
      (2, 'director@acme.test',            'Daniela Solís'),
      (3, 'gerente.tecnologia@acme.test',  'Héctor Ramírez'),
      (4, 'gerente.comercial@acme.test',   'Patricia Luna'),
      (5, 'gerente.operaciones@acme.test', 'Sergio Aguilar'),
      (6, 'gerente.personas@acme.test',    'Mónica Duarte'),
      (7, 'gerente.finanzas@acme.test',    'Ricardo Beltrán'),
      (8, 'rh@acme.test',                  'Claudia Mendoza')
    ) v(n, email, full_name)
    cross join (select password_hash from user_account where id = admin) admin_user;

  -- Reclutador: can request and recruit.
  insert into user_role (user_id, role_id, tenant_id)
  select u.id, r.id, t
    from user_account u
    join role r on r.tenant_id = t and r.key in ('requester', 'recruiter')
   where u.tenant_id = t and u.email = 'reclutador@acme.test';

  -- Director: direction and approver.
  insert into user_role (user_id, role_id, tenant_id)
  select u.id, r.id, t
    from user_account u
    join role r on r.tenant_id = t and r.key in ('direction', 'approver')
   where u.tenant_id = t and u.email = 'director@acme.test';

  -- The five department managers approve level one.
  insert into user_role (user_id, role_id, tenant_id)
  select u.id, r.id, t
    from user_account u
    join role r on r.tenant_id = t and r.key in ('approver', 'requester')
   where u.tenant_id = t and u.email like 'gerente.%@acme.test';

  -- RH manager manages the org tree and the import.
  insert into user_role (user_id, role_id, tenant_id)
  select u.id, r.id, t
    from user_account u
    join role r on r.tenant_id = t and r.key = 'rh_manager'
   where u.tenant_id = t and u.email = 'rh@acme.test';

  -- One approver per department at level one, the director at level two for the whole tenant.
  insert into request_approver (id, tenant_id, organization_id, unit_id, level, user_id, active, created_at)
  select ('e2000000-0000-4000-8000-' || lpad(row_number() over (order by u.code)::text, 12, '0'))::uuid,
         t, null, u.id, 1, ua.id, true, now() - interval '80 days'
    from org_unit u
    join user_account ua on ua.tenant_id = t
      and ua.email = case u.code
        when 'TEC' then 'gerente.tecnologia@acme.test'
        when 'COM' then 'gerente.comercial@acme.test'
        when 'OPE' then 'gerente.operaciones@acme.test'
        when 'PEO' then 'gerente.personas@acme.test'
        when 'FIN' then 'gerente.finanzas@acme.test'
      end
   where u.tenant_id = t and u.code in ('TEC', 'COM', 'OPE', 'PEO', 'FIN');

  -- Every area inherits the manager of its department, so a request in an area has somebody at
  -- level two instead of falling straight to the tenant default.
  insert into request_approver (id, tenant_id, organization_id, unit_id, level, user_id, active, created_at)
  select ('e2000000-0000-4000-8000-' || lpad((100 + row_number() over (order by u.code))::text, 12, '0'))::uuid,
         t, null, u.id, 1, ua.id, true, now() - interval '80 days'
    from org_unit u
    join org_unit p on p.id = u.parent_id
    join user_account ua on ua.tenant_id = t
      and ua.email = case p.code
        when 'TEC' then 'gerente.tecnologia@acme.test'
        when 'COM' then 'gerente.comercial@acme.test'
        when 'OPE' then 'gerente.operaciones@acme.test'
        when 'PEO' then 'gerente.personas@acme.test'
        when 'FIN' then 'gerente.finanzas@acme.test'
      end
   where u.tenant_id = t and u.kind = 'area';

  insert into request_approver (id, tenant_id, organization_id, unit_id, level, user_id, active, created_at)
  values ('e2000000-0000-4000-8000-000000000100', t, null, null, 2,
          (select id from user_account where tenant_id = t and email = 'director@acme.test'),
          true, now() - interval '80 days');

  -- ---------------------------------------------------- Requests and vacancies
  select id into requester_user from user_account where tenant_id = t and email = 'reclutador@acme.test';

  for k in 1..13 loop
    i := k + 6;  -- templates 7..19
    tpl_id := ('30000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;
    pos_id := ('20000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;
    select p.unit_id into v_unit from position p where p.id = pos_id;
    select name into unit_name from org_unit where id = v_unit;

    req_id := ('70000000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid;
    v_id := ('80000000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid;
    req_status := case when k = 13 then 'filled' else 'approved' end;
    v_status := case when k = 13 then 'closed_filled' when k in (11, 12) then 'paused' else 'open' end;

    insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                   target_start_date, justification, budget_monthly, funding_source, status,
                                   approval_round, requester_id, created_at, sent_at)
    values (req_id, t, 'new', v_unit, tpl_id, pos_id, 1,
            current_date + 20 + k,
            'Cubrir la plaza de ' || titles[i] || ' para sostener el plan de ' || unit_name || '.',
            (sal_min[i] + sal_max[i]) / 2, 'Presupuesto de operación', req_status,
            1, requester_user, now() - (50 - k * 2) * interval '1 day', now() - (49 - k * 2) * interval '1 day');

    insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
    values (('71000000-0000-4000-8000-' || lpad((k * 10 + 1)::text, 12, '0'))::uuid, t, req_id, 1, 1, 'approved', null, null, 'automatic', now() - (48 - k * 2) * interval '1 day'),
           (('71000000-0000-4000-8000-' || lpad((k * 10 + 2)::text, 12, '0'))::uuid, t, req_id, 1, 2, 'approved', null, admin, 'Administrador', now() - (47 - k * 2) * interval '1 day');

    insert into vacancy (id, tenant_id, request_id, template_id, template_version, template_snapshot,
                         unit_id, position_id, openings, filled_count, visibility, status, target_date,
                         closed_reason, created_at)
    select v_id, t, req_id, tpl_id, 1,
           jsonb_build_object(
             'name', jt.name,
             'positionTitle', p.title,
             'unitName', u.name,
             'purpose', jt.purpose,
             'description', jt.description,
             'salaryMin', jt.salary_min,
             'salaryMax', jt.salary_max,
             'version', jt.version,
             'responsibilities', coalesce((select jsonb_agg(r.text order by r.position) from job_template_responsibility r where r.template_id = jt.id), '[]'::jsonb),
             'skills', coalesce((select jsonb_agg(jsonb_build_object('name', s.name, 'required', s.required)) from job_template_skill s where s.template_id = jt.id), '[]'::jsonb),
             'documents', coalesce((select jsonb_agg(dt.name) from job_template_document d join document_type dt on dt.id = d.document_type_id where d.template_id = jt.id), '[]'::jsonb)),
           v_unit, pos_id, 1, 0, 'external', v_status, current_date + 30,
           case when v_status = 'closed_filled' then 'filled' end,
           now() - (40 - k * 2) * interval '1 day'
      from job_template jt
      join position p on p.id = jt.position_id
      join org_unit u on u.id = jt.unit_id
     where jt.id = tpl_id;

    channels := case when k <= 9 then array['linkedin', 'indeed', 'computrabajo'] else array['facebook', 'occ_mundial'] end;

    foreach ch_key in array channels loop
      select id into ch_id from publication_channel where tenant_id = t and key = ch_key;
      select id, name into pt_id, ch_name from publication_template where tenant_id = t and channel_id = ch_id;

      vc_seq := vc_seq + 1;
      insert into vacancy_channel (id, tenant_id, vacancy_id, channel_id, publication_template_id)
      values (('90000000-0000-4000-8000-' || lpad(vc_seq::text, 12, '0'))::uuid, t, v_id, ch_id, pt_id);

      pub_seq := pub_seq + 1;
      insert into publication_record (id, tenant_id, vacancy_channel_id, published_at, url, status, cost, recorded_by)
      values (('a1000000-0000-4000-8000-' || lpad(pub_seq::text, 12, '0'))::uuid, t,
              ('90000000-0000-4000-8000-' || lpad(vc_seq::text, 12, '0'))::uuid,
              now() - (39 - k * 2) * interval '1 day',
              'https://' || replace(lower(ch_name), ' ', '-') || '.example.test/vacantes/' || k || '-' || vc_seq,
              case when k = 13 then 'closed' when k in (11, 12) then 'paused' else 'published' end,
              case ch_key when 'indeed' then 2500 when 'computrabajo' then 1500 when 'occ_mundial' then 1800 else 0 end,
              admin);
    end loop;

    v_unit := null;
  end loop;

  -- Three requests waiting for the second level, so the approval queue is not empty.
  for k in 14..16 loop
    i := case k when 14 then 8 when 15 then 12 else 16 end;
    tpl_id := ('30000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;
    pos_id := ('20000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;
    select p.unit_id into v_unit from position p where p.id = pos_id;

    req_id := ('70000000-0000-4000-8000-' || lpad(k::text, 12, '0'))::uuid;

    insert into headcount_request (id, tenant_id, kind, unit_id, template_id, position_id, headcount,
                                   target_start_date, justification, budget_monthly, funding_source, status,
                                   approval_round, requester_id, created_at, sent_at)
    values (req_id, t, 'new', v_unit, tpl_id, pos_id, 1,
            current_date + 30 + k,
            'Refuerzo de ' || titles[i] || ' para el siguiente trimestre, con presupuesto ya autorizado.',
            (sal_min[i] + sal_max[i]) / 2, 'Presupuesto de operación', 'pending_approval',
            1, requester_user, now() - (10 - (k - 14)) * interval '1 day', now() - (9 - (k - 14)) * interval '1 day');

    insert into request_approval (id, tenant_id, request_id, round, level, decision, reason, actor_id, role_at_decision, decided_at)
    values (('71000000-0000-4000-8000-' || lpad((k * 10 + 1)::text, 12, '0'))::uuid, t, req_id, 1, 1,
            'approved', null, null, 'automatic', now() - (8 - (k - 14)) * interval '1 day');
  end loop;

  -- ------------------------------------------------------------ Questionnaires
  insert into questionnaire (id, tenant_id, scope, job_template_id, name, version, active, created_at) values
    (q_general, t, 'general', null, 'Cuestionario general de admisión', 1, true, now() - interval '100 days'),
    (q_dev,     t, 'job', ('30000000-0000-4000-8000-' || lpad('7', 12, '0'))::uuid,
                'Cuestionario técnico de desarrollo', 1, true, now() - interval '100 days'),
    (q_dat,     t, 'job', ('30000000-0000-4000-8000-' || lpad('10', 12, '0'))::uuid,
                'Cuestionario de datos y analítica', 1, true, now() - interval '100 days'),
    (q_ven,     t, 'job', ('30000000-0000-4000-8000-' || lpad('12', 12, '0'))::uuid,
                'Cuestionario comercial', 1, true, now() - interval '100 days'),
    (q_qa,      t, 'job', ('30000000-0000-4000-8000-' || lpad('9', 12, '0'))::uuid,
                'Cuestionario de calidad', 1, true, now() - interval '100 days');

  insert into questionnaire_question (id, tenant_id, questionnaire_id, code, order_no, kind, prompt, help,
                                      required, knockout, red_flag, options, expected_value) values
    (('b2000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid,  t, q_general, 'autorizacion_datos', 1, 'yes_no',
     '¿Autorizas el tratamiento de tus datos personales para este proceso?', 'Sin la autorización no podemos continuar.', true, true, false, '[]'::jsonb, 'false'::jsonb),
    (('b2000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid,  t, q_general, 'disponibilidad_viaje', 2, 'yes_no',
     '¿Tienes disponibilidad para viajar dentro de la república?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid,  t, q_general, 'expectativa_salarial', 3, 'number',
     '¿Cuál es tu expectativa salarial mensual, en pesos?', 'Considera el sueldo bruto mensual.', true, false, true, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('4', 12, '0'))::uuid,  t, q_general, 'motivo_cambio', 4, 'text',
     '¿Por qué buscas un cambio de empleo?', null, false, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('5', 12, '0'))::uuid,  t, q_general, 'fuente', 5, 'single_choice',
     '¿Cómo conociste la vacante?', null, false, false, false,
     '["LinkedIn", "Indeed", "Computrabajo", "Recomendación", "Otro"]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('6', 12, '0'))::uuid,  t, q_general, 'detalle_fuente', 6, 'text',
     'Cuéntanos cómo llegaste a la vacante.', null, false, false, false, '[]'::jsonb, null),

    (('b2000000-0000-4000-8000-' || lpad('11', 12, '0'))::uuid, t, q_dev, 'anios_experiencia', 1, 'number',
     '¿Cuántos años de experiencia tienes desarrollando software?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('12', 12, '0'))::uuid, t, q_dev, 'stack_principal', 2, 'single_choice',
     '¿Cuál es tu stack principal?', null, true, false, false, '[".NET", "Node.js", "Java", "Python", "Otro"]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('13', 12, '0'))::uuid, t, q_dev, 'modalidad', 3, 'single_choice',
     '¿Qué modalidad de trabajo prefieres?', null, true, false, false, '["Presencial", "Híbrido", "Remoto"]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('14', 12, '0'))::uuid, t, q_dev, 'repositorio', 4, 'text',
     'Comparte la liga de tu repositorio o portafolio.', null, false, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('15', 12, '0'))::uuid, t, q_dev, 'detalle_remoto', 5, 'text',
     'Describe tu experiencia trabajando en remoto.', null, false, false, false, '[]'::jsonb, null),

    (('b2000000-0000-4000-8000-' || lpad('21', 12, '0'))::uuid, t, q_dat, 'herramientas', 1, 'multi_choice',
     '¿Qué herramientas de datos dominas?', null, true, false, false,
     '["SQL", "Power BI", "Python", "Looker", "Excel avanzado"]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('22', 12, '0'))::uuid, t, q_dat, 'anios_sql', 2, 'number',
     '¿Cuántos años llevas escribiendo SQL en producción?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('23', 12, '0'))::uuid, t, q_dat, 'tableros', 3, 'yes_no',
     '¿Has construido tableros para dirección?', null, false, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('24', 12, '0'))::uuid, t, q_dat, 'certificacion', 4, 'text',
     '¿Qué certificación de datos tienes, si alguna?', null, false, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('25', 12, '0'))::uuid, t, q_dat, 'detalle_tableros', 5, 'text',
     'Describe el tablero más relevante que hayas construido.', null, false, false, false, '[]'::jsonb, null),

    (('b2000000-0000-4000-8000-' || lpad('31', 12, '0'))::uuid, t, q_ven, 'licencia', 1, 'yes_no',
     '¿Cuentas con licencia de conducir vigente?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('32', 12, '0'))::uuid, t, q_ven, 'anios_ventas', 2, 'number',
     '¿Cuántos años de experiencia tienes en ventas B2B?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('33', 12, '0'))::uuid, t, q_ven, 'crm', 3, 'single_choice',
     '¿Qué CRM has usado con más frecuencia?', null, false, false, false, '["HubSpot", "Salesforce", "Pipedrive", "Otro"]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('34', 12, '0'))::uuid, t, q_ven, 'viajes', 4, 'yes_no',
     '¿Puedes viajar dos veces al mes?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('35', 12, '0'))::uuid, t, q_ven, 'detalle_viajes', 5, 'text',
     'Describe tu disponibilidad y experiencias de viaje de trabajo.', null, false, false, false, '[]'::jsonb, null),

    (('b2000000-0000-4000-8000-' || lpad('41', 12, '0'))::uuid, t, q_qa, 'automatizacion', 1, 'yes_no',
     '¿Has automatizado pruebas de interfaz?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('42', 12, '0'))::uuid, t, q_qa, 'herramientas_qa', 2, 'multi_choice',
     '¿Qué herramientas de prueba has usado?', null, true, false, false,
     '["Playwright", "Selenium", "Cypress", "Postman", "JMeter"]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('43', 12, '0'))::uuid, t, q_qa, 'anios_qa', 3, 'number',
     '¿Cuántos años de experiencia tienes en calidad de software?', null, true, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('44', 12, '0'))::uuid, t, q_qa, 'accesibilidad', 4, 'yes_no',
     '¿Has validado accesibilidad con lectores de pantalla?', null, false, false, false, '[]'::jsonb, null),
    (('b2000000-0000-4000-8000-' || lpad('45', 12, '0'))::uuid, t, q_qa, 'detalle_automatizacion', 5, 'text',
     'Describe la suite de pruebas que más te enorgullece.', null, false, false, false, '[]'::jsonb, null);

  insert into questionnaire_condition (id, tenant_id, question_id, depends_on_question_id, operator, value) values
    (('b3000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, t,
     ('b2000000-0000-4000-8000-' || lpad('6', 12, '0'))::uuid,
     ('b2000000-0000-4000-8000-' || lpad('5', 12, '0'))::uuid, 'not_equals', '"Otro"'::jsonb),
    (('b3000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid, t,
     ('b2000000-0000-4000-8000-' || lpad('15', 12, '0'))::uuid,
     ('b2000000-0000-4000-8000-' || lpad('13', 12, '0'))::uuid, 'equals', '"Remoto"'::jsonb),
    (('b3000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid, t,
     ('b2000000-0000-4000-8000-' || lpad('25', 12, '0'))::uuid,
     ('b2000000-0000-4000-8000-' || lpad('23', 12, '0'))::uuid, 'is_true', null),
    (('b3000000-0000-4000-8000-' || lpad('4', 12, '0'))::uuid, t,
     ('b2000000-0000-4000-8000-' || lpad('35', 12, '0'))::uuid,
     ('b2000000-0000-4000-8000-' || lpad('34', 12, '0'))::uuid, 'is_true', null),
    (('b3000000-0000-4000-8000-' || lpad('5', 12, '0'))::uuid, t,
     ('b2000000-0000-4000-8000-' || lpad('45', 12, '0'))::uuid,
     ('b2000000-0000-4000-8000-' || lpad('41', 12, '0'))::uuid, 'is_true', null);

  -- -------------------------------------------------------- Contract templates
  insert into contract_template (id, tenant_id, name, contract_type, body, active, created_by, created_at, updated_at) values
    (('c1000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid, t,
     'Contrato individual de trabajo por tiempo indeterminado', 'permanent',
     'Contrato individual de trabajo que celebran, por una parte Empresa de Desarrollo, S.A. de C.V., '
     || 'representada por su apoderado legal, y por la otra {candidate}, con domicilio en {address}. '
     || 'El trabajador prestará sus servicios como {position} en el área de {unit}, con un salario '
     || 'mensual bruto de {salary} MXN, a partir del {startDate}. Son aplicables la Ley Federal del '
     || 'Trabajo y el reglamento interior de la empresa.', true, admin, now() - interval '200 days', now() - interval '90 days'),
    (('c1000000-0000-4000-8000-' || lpad('2', 12, '0'))::uuid, t,
     'Contrato por tiempo determinado', 'temporary',
     'Contrato individual de trabajo por tiempo determinado que celebran Empresa de Desarrollo, S.A. de C.V. '
     || 'y {candidate}, para cubrir la plaza de {position} durante el periodo del {startDate} al {endDate}. '
     || 'El salario mensual bruto será de {salary} MXN. Al término del periodo, la relación laboral concluye '
     || 'sin responsabilidad para las partes, salvo renovación por escrito.', true, admin, now() - interval '200 days', now() - interval '90 days'),
    (('c1000000-0000-4000-8000-' || lpad('3', 12, '0'))::uuid, t,
     'Convenio de prácticas profesionales', 'internship',
     'Convenio de prácticas profesionales entre Empresa de Desarrollo, S.A. de C.V. y {candidate}, estudiante '
     || 'de la carrera de {career}, para realizar prácticas en el área de {unit} como {position}, del '
     || '{startDate} al {endDate}, con una beca mensual de {stipend} MXN. El convenio no genera relación laboral '
     || 'y se rige por el programa de vinculación de la institución educativa.', true, admin, now() - interval '200 days', now() - interval '90 days');

  -- --------------------------------------------------------------- Employees
  -- One employee per seat: 1..20 take the template seats, 21..32 the area coordinators and 33..55
  -- the generic ones. The manager is the coordinator of the employee's area (+14) or the
  -- department manager, so the chain reaches the director.
  for i in 1..55 loop
    emp_pos := ('20000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;

    if i <= 20 then
      emp_unit := case unit_codes[i]
        when 'DIR' then 1 when 'TEC' then 2 when 'COM' then 3 when 'OPE' then 4
        when 'PEO' then 5 when 'FIN' then 6 when 'DEV' then 7 when 'QA' then 8
        when 'INF' then 9 when 'DAT' then 10 when 'VEN' then 11 when 'MKT' then 12
        when 'ENT' then 13 when 'SOP' then 14 when 'REC' then 15 when 'ADM' then 16
        when 'CON' then 17 when 'TES' then 18
      end;
    elsif i <= 32 then
      emp_unit := i - 14;
    else
      emp_unit := 7 + ((i - 33) % 12);
    end if;

    emp_name := first_names[((i - 1) % 24) + 1] || ' ' || last_names[((i - 1) % 24) + 1] || ' ' ||
                last_names[((i + 6) % 24) + 1];
    emp_mail := 'empleado' || lpad(i::text, 3, '0') || '@empresa.test';
    emp_hire := current_date - ((i * 37) % 2400) - 200;

    insert into employee (id, tenant_id, employee_number, full_name, work_email, position_id, unit_id,
                          manager_id, hire_date, status, termination_type, termination_date, termination_reason, created_at)
    values (('d0000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid, t,
            'EMP-' || lpad(i::text, 4, '0'), emp_name, emp_mail, emp_pos,
            ('10000000-0000-4000-8000-' || lpad(emp_unit::text, 12, '0'))::uuid,
            null, emp_hire,
            case when i >= 53 then 'terminated' else 'active' end,
            case when i >= 53 then 'voluntary' end,
            case when i >= 53 then emp_hire + 300 end,
            case when i >= 53 then 'Renuncia voluntaria' end,
            emp_hire - interval '10 days');
  end loop;

  -- The chain is filled in a second pass: a manager can be an employee inserted later.
  update employee e
     set manager_id = ('d0000000-0000-4000-8000-' || lpad('1', 12, '0'))::uuid
    from generate_series(2, 6) g
   where e.id = ('d0000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid;

  -- Coordinators (21..32) report to the manager of their department.
  update employee e
     set manager_id = ('d0000000-0000-4000-8000-' || lpad((case
       when un <= 10 then 2
       when un <= 12 then 3
       when un <= 14 then 4
       when un <= 16 then 5
       else 6
     end)::text, 12, '0'))::uuid
    from position p, generate_series(7, 18) un
   where p.id = e.position_id
     and p.unit_id = ('10000000-0000-4000-8000-' || lpad(un::text, 12, '0'))::uuid
     and e.id between ('d0000000-0000-4000-8000-' || lpad('21', 12, '0'))::uuid
                  and ('d0000000-0000-4000-8000-' || lpad('32', 12, '0'))::uuid;

  -- Everyone else reports to the coordinator of the area, or to the director when the seat is in
  -- the direction itself.
  update employee e
     set manager_id = ('d0000000-0000-4000-8000-' ||
         lpad((case when un = 1 then 1 else un + 14 end)::text, 12, '0'))::uuid
    from position p, generate_series(1, 18) un
   where p.id = e.position_id
     and p.unit_id = ('10000000-0000-4000-8000-' || lpad(un::text, 12, '0'))::uuid
     and (e.id between ('d0000000-0000-4000-8000-' || lpad('7', 12, '0'))::uuid
                   and ('d0000000-0000-4000-8000-' || lpad('20', 12, '0'))::uuid
          or e.id between ('d0000000-0000-4000-8000-' || lpad('33', 12, '0'))::uuid
                     and ('d0000000-0000-4000-8000-' || lpad('55', 12, '0'))::uuid);

  -- Units 1..6 are led by employees 1..6; areas 7..18 by their coordinators, employees 21..32.
  update org_unit u
     set manager_employee_id = ('d0000000-0000-4000-8000-' ||
         lpad((case when g <= 6 then g else g + 14 end)::text, 12, '0'))::uuid
    from generate_series(1, 18) g
   where u.tenant_id = t and u.id = ('10000000-0000-4000-8000-' || lpad(g::text, 12, '0'))::uuid;

  -- --------------------------------------------------- Candidates and pipeline
  for i in 1..18 loop
    cand_id := ('f0000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;
    app_id := ('f1000000-0000-4000-8000-' || lpad(i::text, 12, '0'))::uuid;

    select id into ch_id from publication_channel where tenant_id = t
      and key = (array['linkedin', 'indeed', 'computrabajo', 'facebook'])[((i - 1) % 4) + 1];

    insert into candidate (id, tenant_id, full_name, email, phone, source_channel_id, blocked, last_activity_at, created_at)
    values (cand_id, t, candidate_names[i],
            'candidato' || lpad(i::text, 2, '0') || '@example.test',
            '+52 81 ' || (10000000 + i * 137)::text,
            ch_id, false, now() - ((i % 5) + 1) * interval '1 day',
            now() - (20 + i) * interval '1 day');

    v_id := ('80000000-0000-4000-8000-' || lpad((((i - 1) % 13) + 1)::text, 12, '0'))::uuid;

    select array_agg(id order by position) into stage_ids from pipeline_stage where tenant_id = t;

    insert into application (id, tenant_id, vacancy_id, candidate_id, current_stage_id, previous_stage_id,
                             current_since, source_channel_id, screening_result, status, needs_review)
    values (app_id, t, v_id, cand_id,
            stage_ids[stage_steps[i]],
            case when stage_steps[i] = 1 then null else stage_ids[stage_steps[i] - 1] end,
            now() - ((18 - i) + 1) * interval '1 day', ch_id,
            case when stage_steps[i] >= 2 then 'passed' end,
            case when stage_steps[i] = 6 then 'closed' else 'active' end,
            false);

    for s in 1..stage_steps[i] loop
      insert into stage_transition (id, tenant_id, application_id, from_stage_id, to_stage_id, actor_id, occurred_at)
      values (gen_random_uuid(), t, app_id,
              case when s = 1 then null else stage_ids[s - 1] end,
              stage_ids[s], admin,
              now() - ((stage_steps[i] - s) * 2 + 1) * interval '1 day');
    end loop;
  end loop;

  update vacancy v
     set filled_count = least(v.openings, hires.total)
    from (select vacancy_id, count(*) as total
            from application
           where tenant_id = t and status = 'closed'
           group by vacancy_id) hires
   where v.tenant_id = t and v.id = hires.vacancy_id;

end
$$;
