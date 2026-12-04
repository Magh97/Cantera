-- Rows the browser suite creates, cleared before every run.
--
-- The suite owns this database. Leaving its fixtures behind is how a five-hundred-position chart
-- stops being drawable and a test that passed last week fails today for a reason nobody can see in
-- the diff. Users, roles, catalogues and settings stay: the suite signs in with them.
--
-- audit_log is append-only by design and is not touched.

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
