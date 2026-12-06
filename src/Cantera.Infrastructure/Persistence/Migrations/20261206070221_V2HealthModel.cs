using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2HealthModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "health_access_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_access_log", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_access_log_candidate_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_access_log_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_access_log_user_account_actor_id",
                        column: x => x.actor_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "health_questionnaire",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_questionnaire", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_questionnaire_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_questionnaire_user_account_published_by",
                        column: x => x.published_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "health_question",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    questionnaire_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    help_text = table.Column<string>(type: "text", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    position = table.Column<short>(type: "smallint", nullable: false),
                    required = table.Column<bool>(type: "boolean", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_question", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_question_health_questionnaire_questionnaire_id",
                        column: x => x.questionnaire_id,
                        principalTable: "health_questionnaire",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_question_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "health_option",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    label = table.Column<string>(type: "text", nullable: false),
                    position = table.Column<short>(type: "smallint", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_option", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_option_health_question_question_id",
                        column: x => x.question_id,
                        principalTable: "health_question",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_option_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "health_answer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    questionnaire_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    option_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text_value = table.Column<string>(type: "text", nullable: true),
                    number_value = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    boolean_value = table.Column<bool>(type: "boolean", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_answer", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_answer_candidate_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_answer_health_option_option_id",
                        column: x => x.option_id,
                        principalTable: "health_option",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_answer_health_question_question_id",
                        column: x => x.question_id,
                        principalTable: "health_question",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_answer_health_questionnaire_questionnaire_id",
                        column: x => x.questionnaire_id,
                        principalTable: "health_questionnaire",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_answer_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "health_condition",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_option_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effect = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_condition", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_condition_health_option_parent_option_id",
                        column: x => x.parent_option_id,
                        principalTable: "health_option",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_condition_health_question_parent_question_id",
                        column: x => x.parent_question_id,
                        principalTable: "health_question",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_condition_health_question_question_id",
                        column: x => x.question_id,
                        principalTable: "health_question",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_condition_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "health_rule",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    option_id = table.Column<Guid>(type: "uuid", nullable: false),
                    procedure_key = table.Column<string>(type: "text", nullable: false),
                    priority = table.Column<string>(type: "text", nullable: false),
                    alert_text = table.Column<string>(type: "text", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_rule", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_rule_health_option_option_id",
                        column: x => x.option_id,
                        principalTable: "health_option",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_rule_health_question_question_id",
                        column: x => x.question_id,
                        principalTable: "health_question",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_rule_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "health_procedure",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    priority = table.Column<string>(type: "text", nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true),
                    assigned_to = table.Column<Guid>(type: "uuid", nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attended_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_procedure", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_procedure_candidate_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_procedure_health_rule_rule_id",
                        column: x => x.rule_id,
                        principalTable: "health_rule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_procedure_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_procedure_user_account_assigned_to",
                        column: x => x.assigned_to,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_health_procedure_user_account_attended_by",
                        column: x => x.attended_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "health_procedure_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    procedure_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "text", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_procedure_log", x => x.id);
                    table.ForeignKey(
                        name: "FK_health_procedure_log_health_procedure_procedure_id",
                        column: x => x.procedure_id,
                        principalTable: "health_procedure",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_procedure_log_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_health_procedure_log_user_account_actor_id",
                        column: x => x.actor_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_health_access_log_actor_id",
                table: "health_access_log",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_access_log_candidate_id",
                table: "health_access_log",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_access_log_tenant_id_candidate_id_occurred_at",
                table: "health_access_log",
                columns: new[] { "tenant_id", "candidate_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_health_answer_candidate_id_questionnaire_id_question_id",
                table: "health_answer",
                columns: new[] { "candidate_id", "questionnaire_id", "question_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_health_answer_option_id",
                table: "health_answer",
                column: "option_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_answer_question_id",
                table: "health_answer",
                column: "question_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_answer_questionnaire_id",
                table: "health_answer",
                column: "questionnaire_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_answer_tenant_id_candidate_id_submitted_at",
                table: "health_answer",
                columns: new[] { "tenant_id", "candidate_id", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_health_condition_parent_option_id",
                table: "health_condition",
                column: "parent_option_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_condition_parent_question_id",
                table: "health_condition",
                column: "parent_question_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_condition_question_id_parent_option_id",
                table: "health_condition",
                columns: new[] { "question_id", "parent_option_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_health_condition_tenant_id",
                table: "health_condition",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_option_question_id_key",
                table: "health_option",
                columns: new[] { "question_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_health_option_tenant_id",
                table: "health_option",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "health_procedure_open",
                table: "health_procedure",
                columns: new[] { "candidate_id", "rule_id" },
                unique: true,
                filter: "status = 'open'");

            migrationBuilder.CreateIndex(
                name: "IX_health_procedure_assigned_to",
                table: "health_procedure",
                column: "assigned_to");

            migrationBuilder.CreateIndex(
                name: "IX_health_procedure_attended_by",
                table: "health_procedure",
                column: "attended_by");

            migrationBuilder.CreateIndex(
                name: "IX_health_procedure_rule_id",
                table: "health_procedure",
                column: "rule_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_procedure_tenant_id_status_priority",
                table: "health_procedure",
                columns: new[] { "tenant_id", "status", "priority" });

            migrationBuilder.CreateIndex(
                name: "IX_health_procedure_log_actor_id",
                table: "health_procedure_log",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_procedure_log_procedure_id_occurred_at",
                table: "health_procedure_log",
                columns: new[] { "procedure_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_health_procedure_log_tenant_id",
                table: "health_procedure_log",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_question_questionnaire_id_key",
                table: "health_question",
                columns: new[] { "questionnaire_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_health_question_tenant_id_position",
                table: "health_question",
                columns: new[] { "tenant_id", "position" });

            migrationBuilder.CreateIndex(
                name: "health_questionnaire_published",
                table: "health_questionnaire",
                column: "tenant_id",
                unique: true,
                filter: "status = 'published'");

            migrationBuilder.CreateIndex(
                name: "IX_health_questionnaire_published_by",
                table: "health_questionnaire",
                column: "published_by");

            migrationBuilder.CreateIndex(
                name: "IX_health_questionnaire_tenant_id_version",
                table: "health_questionnaire",
                columns: new[] { "tenant_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_health_rule_option_id",
                table: "health_rule",
                column: "option_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_rule_question_id",
                table: "health_rule",
                column: "question_id");

            migrationBuilder.CreateIndex(
                name: "IX_health_rule_tenant_id_key",
                table: "health_rule",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            migrationBuilder.Sql("""
                alter table health_questionnaire enable row level security;
                alter table health_questionnaire force row level security;
                create policy tenant_isolation on health_questionnaire
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_question enable row level security;
                alter table health_question force row level security;
                create policy tenant_isolation on health_question
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_option enable row level security;
                alter table health_option force row level security;
                create policy tenant_isolation on health_option
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_answer enable row level security;
                alter table health_answer force row level security;
                create policy tenant_isolation on health_answer
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_condition enable row level security;
                alter table health_condition force row level security;
                create policy tenant_isolation on health_condition
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_rule enable row level security;
                alter table health_rule force row level security;
                create policy tenant_isolation on health_rule
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_procedure enable row level security;
                alter table health_procedure force row level security;
                create policy tenant_isolation on health_procedure
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_procedure_log enable row level security;
                alter table health_procedure_log force row level security;
                create policy tenant_isolation on health_procedure_log
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table health_access_log enable row level security;
                alter table health_access_log force row level security;
                create policy tenant_isolation on health_access_log
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                -- V2-029. The access log and the procedure log are evidence: a read or an attention
                -- is recorded, never rewritten.
                create function health_log_append_only() returns trigger as $$
                begin
                    raise exception 'health log is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a new entry instead of editing the history.';
                end;
                $$ language plpgsql;

                create trigger health_access_log_no_update
                    before update on health_access_log
                    for each row execute function health_log_append_only();
                create trigger health_access_log_no_delete
                    before delete on health_access_log
                    for each row execute function health_log_append_only();

                create trigger health_procedure_log_no_update
                    before update on health_procedure_log
                    for each row execute function health_log_append_only();
                create trigger health_procedure_log_no_delete
                    before delete on health_procedure_log
                    for each row execute function health_log_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "health_access_log");

            migrationBuilder.DropTable(
                name: "health_answer");

            migrationBuilder.DropTable(
                name: "health_condition");

            migrationBuilder.DropTable(
                name: "health_procedure_log");

            migrationBuilder.DropTable(
                name: "health_procedure");

            migrationBuilder.DropTable(
                name: "health_rule");

            migrationBuilder.DropTable(
                name: "health_option");

            migrationBuilder.DropTable(
                name: "health_question");

            migrationBuilder.DropTable(
                name: "health_questionnaire");

            migrationBuilder.Sql("drop function if exists health_log_append_only();");
        }
    }
}
