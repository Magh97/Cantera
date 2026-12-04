using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Questionnaires : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "questionnaire",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "text", nullable: false),
                    job_template_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_questionnaire", x => x.id);
                    table.CheckConstraint("questionnaire_job_template_check", "(scope = 'job') = (job_template_id is not null)");
                    table.CheckConstraint("questionnaire_scope_check", "scope in ('general','job')");
                    table.ForeignKey(
                        name: "FK_questionnaire_job_template_job_template_id",
                        column: x => x.job_template_id,
                        principalTable: "job_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "screening_decision",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    result = table.Column<string>(type: "text", nullable: false),
                    answers = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    summary = table.Column<string>(type: "text", nullable: true),
                    reason_code = table.Column<string>(type: "text", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_screening_decision", x => x.id);
                    table.CheckConstraint("screening_decision_result_check", "result in ('passed','failed','unknown')");
                    table.ForeignKey(
                        name: "FK_screening_decision_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_screening_decision_user_account_decided_by",
                        column: x => x.decided_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "questionnaire_question",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    questionnaire_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    order_no = table.Column<short>(type: "smallint", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    prompt = table.Column<string>(type: "text", nullable: false),
                    help = table.Column<string>(type: "text", nullable: true),
                    required = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    knockout = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    red_flag = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    options = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    expected_value = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_questionnaire_question", x => x.id);
                    table.CheckConstraint("questionnaire_question_kind_check", "kind in ('yes_no','single_choice','multi_choice','number','date','text')");
                    table.ForeignKey(
                        name: "FK_questionnaire_question_questionnaire_questionnaire_id",
                        column: x => x.questionnaire_id,
                        principalTable: "questionnaire",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vacancy_questionnaire",
                columns: table => new
                {
                    vacancy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    questionnaire_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    questionnaire_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vacancy_questionnaire", x => new { x.vacancy_id, x.questionnaire_id });
                    table.ForeignKey(
                        name: "FK_vacancy_questionnaire_questionnaire_questionnaire_id",
                        column: x => x.questionnaire_id,
                        principalTable: "questionnaire",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_vacancy_questionnaire_vacancy_vacancy_id",
                        column: x => x.vacancy_id,
                        principalTable: "vacancy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "questionnaire_condition",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    depends_on_question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    @operator = table.Column<string>(name: "operator", type: "text", nullable: false),
                    value = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_questionnaire_condition", x => x.id);
                    table.CheckConstraint("questionnaire_condition_operator_check", "operator in ('equals','not_equals','in','is_true','is_false','greater_than','less_than')");
                    table.CheckConstraint("questionnaire_condition_self_check", "question_id <> depends_on_question_id");
                    table.ForeignKey(
                        name: "FK_questionnaire_condition_questionnaire_question_depends_on_q~",
                        column: x => x.depends_on_question_id,
                        principalTable: "questionnaire_question",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_questionnaire_condition_questionnaire_question_question_id",
                        column: x => x.question_id,
                        principalTable: "questionnaire_question",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_questionnaire_job_template_id",
                table: "questionnaire",
                column: "job_template_id");

            migrationBuilder.CreateIndex(
                name: "questionnaire_active_general",
                table: "questionnaire",
                column: "tenant_id",
                unique: true,
                filter: "scope = 'general' and active");

            migrationBuilder.CreateIndex(
                name: "questionnaire_active_job",
                table: "questionnaire",
                columns: new[] { "tenant_id", "job_template_id" },
                unique: true,
                filter: "scope = 'job' and active");

            migrationBuilder.CreateIndex(
                name: "IX_questionnaire_condition_depends_on_question_id",
                table: "questionnaire_condition",
                column: "depends_on_question_id");

            migrationBuilder.CreateIndex(
                name: "questionnaire_condition_question",
                table: "questionnaire_condition",
                column: "question_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "questionnaire_question_code",
                table: "questionnaire_question",
                columns: new[] { "questionnaire_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "questionnaire_question_order",
                table: "questionnaire_question",
                columns: new[] { "questionnaire_id", "order_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_screening_decision_application_id",
                table: "screening_decision",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "IX_screening_decision_decided_by",
                table: "screening_decision",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "screening_decision_latest",
                table: "screening_decision",
                columns: new[] { "tenant_id", "application_id", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_questionnaire_questionnaire_id",
                table: "vacancy_questionnaire",
                column: "questionnaire_id");

            migrationBuilder.Sql("""
                alter table questionnaire enable row level security;
                alter table questionnaire force row level security;
                create policy tenant_isolation on questionnaire
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table questionnaire_question enable row level security;
                alter table questionnaire_question force row level security;
                create policy tenant_isolation on questionnaire_question
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table questionnaire_condition enable row level security;
                alter table questionnaire_condition force row level security;
                create policy tenant_isolation on questionnaire_condition
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table vacancy_questionnaire enable row level security;
                alter table vacancy_questionnaire force row level security;
                create policy tenant_isolation on vacancy_questionnaire
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table screening_decision enable row level security;
                alter table screening_decision force row level security;
                create policy tenant_isolation on screening_decision
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "questionnaire_condition");

            migrationBuilder.DropTable(
                name: "screening_decision");

            migrationBuilder.DropTable(
                name: "vacancy_questionnaire");

            migrationBuilder.DropTable(
                name: "questionnaire_question");

            migrationBuilder.DropTable(
                name: "questionnaire");
        }
    }
}
