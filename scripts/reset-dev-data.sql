-- Rows the browser suite creates, cleared before every run.
--
-- The suite owns this database. Leaving its fixtures behind is how a five-hundred-position chart
-- stops being drawable and a test that passed last week fails today for a reason nobody can see in
-- the diff. Users, roles, catalogues and settings stay: the suite signs in with them.
--
-- audit_log is append-only by design and is not touched.

-- The health access and procedure logs are append-only too; the suite clears the candidates that
-- own them, so this session asks the trigger to allow the cascade. The flag dies with the session.
select set_config('app.allow_health_delete', 'on', false);

delete from publication_record;
delete from vacancy_channel;
delete from vacancy_questionnaire;
delete from stage_transition;
delete from screening_decision;
delete from interview_feedback;
delete from interview_history;
delete from interview_panel;
delete from interview;
delete from application;
delete from intake;
delete from candidate_event;
delete from candidate_consent;
delete from health_procedure_log;
delete from health_procedure;
delete from health_access_log;
delete from health_answer;
delete from health_condition;
delete from health_rule;
delete from health_option;
delete from health_question;
delete from health_questionnaire;
delete from candidate;
delete from stored_file;
delete from questionnaire_condition;
delete from questionnaire_question;
delete from questionnaire;
delete from vacancy;

delete from request_approval;
delete from headcount_request;
delete from notification_log;

delete from job_template_document;
delete from job_template_responsibility;
delete from job_template_skill;
delete from job_template;

delete from employee;
delete from position;
delete from org_unit;

-- The demo recruiter was created once with an encoding mistake; reset repairs the name so the
-- screens do not show it as "IvÃ¡n". U& keeps this file ASCII and survives a Windows pipe.
update user_account set full_name = U&'Iv\00e1n Pardo' where email = 'reclutador@acme.test';

-- T-138. The real directory links its own account by subject. The Keycloak user has a fixed id,
-- and clearing the link keeps the suite independent of the order the issuer specs run in or of a
-- reimport of the realm.
update user_account set external_subject = null where email = 'directorio@acme.test';
