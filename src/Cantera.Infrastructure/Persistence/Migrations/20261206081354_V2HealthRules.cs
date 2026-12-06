using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2HealthRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // V2-031. Every tenant starts with the three questions and the three rules the health
            // process documents: allergy, Infonavit and Fonacot. A tenant that already created a
            // questionnaire gets the missing pieces in its latest version; the copy is data, so RH
            // edits it afterwards.
            migrationBuilder.Sql("""
                do $$
                declare
                    tenant_row record;
                    v_questionnaire uuid;
                    v_question uuid;
                    v_option uuid;
                begin
                    for tenant_row in select id from tenant loop
                        select id into v_questionnaire
                        from health_questionnaire
                        where tenant_id = tenant_row.id
                        order by (status = 'published') desc, version desc
                        limit 1;

                        if v_questionnaire is null then
                            insert into health_questionnaire
                                (id, tenant_id, version, status, published_at, created_at)
                            values
                                (gen_random_uuid(), tenant_row.id, 1, 'published', now(), now())
                            returning id into v_questionnaire;
                        end if;

                        select id into v_question
                        from health_question
                        where health_question.questionnaire_id = v_questionnaire and health_question.key = 'allergy';
                        if v_question is null then
                            insert into health_question
                                (id, tenant_id, questionnaire_id, key, text, kind, position, required, active, created_at)
                            values (gen_random_uuid(), tenant_row.id, v_questionnaire, 'allergy',
                                '¿Tienes alguna alergia?', 'single_choice', 1, true, true, now())
                            returning id into v_question;
                        end if;

                        select id into v_option
                        from health_option
                        where health_option.question_id = v_question and health_option.key = 'yes';
                        if v_option is null then
                            insert into health_option (id, tenant_id, question_id, key, label, position, active)
                            values (gen_random_uuid(), tenant_row.id, v_question, 'yes', 'Sí', 1, true)
                            returning id into v_option;
                        end if;
                        if not exists (select 1 from health_option where health_option.question_id = v_question and health_option.key = 'no') then
                            insert into health_option (id, tenant_id, question_id, key, label, position, active)
                            values (gen_random_uuid(), tenant_row.id, v_question, 'no', 'No', 2, true);
                        end if;
                        if not exists (select 1 from health_rule where tenant_id = tenant_row.id and key = 'allergy') then
                            insert into health_rule
                                (id, tenant_id, key, name, question_id, option_id, procedure_key,
                                 priority, alert_text, active, created_at)
                            values (gen_random_uuid(), tenant_row.id, 'allergy', 'Alergia declarada',
                                v_question, v_option, 'medical_review', 'high',
                                'Revisar la alergia antes de la propuesta.', true, now());
                        end if;

                        select id into v_question
                        from health_question
                        where health_question.questionnaire_id = v_questionnaire and health_question.key = 'infonavit';
                        if v_question is null then
                            insert into health_question
                                (id, tenant_id, questionnaire_id, key, text, kind, position, required, active, created_at)
                            values (gen_random_uuid(), tenant_row.id, v_questionnaire, 'infonavit',
                                '¿Estás dado de alta en Infonavit?', 'single_choice', 2, true, true, now())
                            returning id into v_question;
                        end if;

                        select id into v_option
                        from health_option
                        where health_option.question_id = v_question and health_option.key = 'yes';
                        if v_option is null then
                            insert into health_option (id, tenant_id, question_id, key, label, position, active)
                            values (gen_random_uuid(), tenant_row.id, v_question, 'yes', 'Sí', 1, true)
                            returning id into v_option;
                        end if;
                        if not exists (select 1 from health_option where health_option.question_id = v_question and health_option.key = 'no') then
                            insert into health_option (id, tenant_id, question_id, key, label, position, active)
                            values (gen_random_uuid(), tenant_row.id, v_question, 'no', 'No', 2, true);
                        end if;
                        if not exists (select 1 from health_rule where tenant_id = tenant_row.id and key = 'infonavit') then
                            insert into health_rule
                                (id, tenant_id, key, name, question_id, option_id, procedure_key,
                                 priority, alert_text, active, created_at)
                            values (gen_random_uuid(), tenant_row.id, 'infonavit', 'Acreditación Infonavit',
                                v_question, v_option, 'infonavit_review', 'medium',
                                'Confirmar la acreditación de Infonavit.', true, now());
                        end if;

                        select id into v_question
                        from health_question
                        where health_question.questionnaire_id = v_questionnaire and health_question.key = 'fonacot';
                        if v_question is null then
                            insert into health_question
                                (id, tenant_id, questionnaire_id, key, text, kind, position, required, active, created_at)
                            values (gen_random_uuid(), tenant_row.id, v_questionnaire, 'fonacot',
                                '¿Tienes crédito Fonacot?', 'single_choice', 3, true, true, now())
                            returning id into v_question;
                        end if;

                        select id into v_option
                        from health_option
                        where health_option.question_id = v_question and health_option.key = 'yes';
                        if v_option is null then
                            insert into health_option (id, tenant_id, question_id, key, label, position, active)
                            values (gen_random_uuid(), tenant_row.id, v_question, 'yes', 'Sí', 1, true)
                            returning id into v_option;
                        end if;
                        if not exists (select 1 from health_option where health_option.question_id = v_question and health_option.key = 'no') then
                            insert into health_option (id, tenant_id, question_id, key, label, position, active)
                            values (gen_random_uuid(), tenant_row.id, v_question, 'no', 'No', 2, true);
                        end if;
                        if not exists (select 1 from health_rule where tenant_id = tenant_row.id and key = 'fonacot') then
                            insert into health_rule
                                (id, tenant_id, key, name, question_id, option_id, procedure_key,
                                 priority, alert_text, active, created_at)
                            values (gen_random_uuid(), tenant_row.id, 'fonacot', 'Crédito Fonacot',
                                v_question, v_option, 'fonacot_review', 'low',
                                'Registrar el crédito Fonacot declarado.', true, now());
                        end if;
                    end loop;
                end $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                delete from health_rule where key in ('allergy', 'infonavit', 'fonacot');
                delete from health_questionnaire
                where version = 1 and status = 'published'
                  and not exists (
                      select 1 from health_answer where health_answer.questionnaire_id = health_questionnaire.id);
                """);
        }
    }
}
