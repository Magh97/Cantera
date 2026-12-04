using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Interviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "competency",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    weight = table.Column<decimal>(type: "numeric(4,3)", nullable: false),
                    position = table.Column<short>(type: "smallint", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competency", x => x.id);
                    table.CheckConstraint("competency_weight_check", "weight > 0 and weight <= 1");
                });

            migrationBuilder.CreateTable(
                name: "interview",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scheduled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_min = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)45),
                    mode = table.Column<string>(type: "text", nullable: false),
                    location = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false, defaultValue: "scheduled"),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_interview", x => x.id);
                    table.CheckConstraint("interview_duration_check", "duration_min between 15 and 480");
                    table.CheckConstraint("interview_mode_check", "mode in ('in_person','phone','video')");
                    table.CheckConstraint("interview_status_check", "status in ('scheduled','completed','cancelled','no_show')");
                    table.ForeignKey(
                        name: "FK_interview_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_interview_user_account_created_by",
                        column: x => x.created_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_feedback",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interview_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interviewer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    scores = table.Column<string>(type: "jsonb", nullable: false),
                    weighted_score = table.Column<decimal>(type: "numeric(4,2)", nullable: true),
                    recommendation = table.Column<string>(type: "text", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_interview_feedback", x => x.id);
                    table.CheckConstraint("interview_feedback_recommendation_check", "recommendation in ('hire','no_hire','undecided')");
                    table.ForeignKey(
                        name: "FK_interview_feedback_interview_interview_id",
                        column: x => x.interview_id,
                        principalTable: "interview",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_interview_feedback_user_account_interviewer_id",
                        column: x => x.interviewer_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interview_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    previous_scheduled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    previous_duration_min = table.Column<short>(type: "smallint", nullable: true),
                    previous_mode = table.Column<string>(type: "text", nullable: true),
                    previous_location = table.Column<string>(type: "text", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_interview_history", x => x.id);
                    table.CheckConstraint("interview_history_action_check", "action in ('rescheduled','cancelled')");
                    table.ForeignKey(
                        name: "FK_interview_history_interview_interview_id",
                        column: x => x.interview_id,
                        principalTable: "interview",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_interview_history_user_account_changed_by",
                        column: x => x.changed_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_panel",
                columns: table => new
                {
                    interview_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_interview_panel", x => new { x.interview_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_interview_panel_interview_interview_id",
                        column: x => x.interview_id,
                        principalTable: "interview",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_interview_panel_user_account_user_id",
                        column: x => x.user_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "competency_key",
                table: "competency",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "competency_position",
                table: "competency",
                columns: new[] { "tenant_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "interview_application",
                table: "interview",
                columns: new[] { "tenant_id", "application_id", "scheduled_at" });

            migrationBuilder.CreateIndex(
                name: "IX_interview_application_id",
                table: "interview",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "IX_interview_created_by",
                table: "interview",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "interview_feedback_version",
                table: "interview_feedback",
                columns: new[] { "interview_id", "interviewer_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_interview_feedback_interviewer_id",
                table: "interview_feedback",
                column: "interviewer_id");

            migrationBuilder.CreateIndex(
                name: "interview_history_slot",
                table: "interview_history",
                columns: new[] { "tenant_id", "interview_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_interview_history_changed_by",
                table: "interview_history",
                column: "changed_by");

            migrationBuilder.CreateIndex(
                name: "IX_interview_history_interview_id",
                table: "interview_history",
                column: "interview_id");

            migrationBuilder.CreateIndex(
                name: "IX_interview_panel_user_id",
                table: "interview_panel",
                column: "user_id");

            migrationBuilder.Sql("""
                alter table competency enable row level security;
                alter table competency force row level security;
                create policy tenant_isolation on competency
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table interview enable row level security;
                alter table interview force row level security;
                create policy tenant_isolation on interview
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table interview_panel enable row level security;
                alter table interview_panel force row level security;
                create policy tenant_isolation on interview_panel
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table interview_feedback enable row level security;
                alter table interview_feedback force row level security;
                create policy tenant_isolation on interview_feedback
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table interview_history enable row level security;
                alter table interview_history force row level security;
                create policy tenant_isolation on interview_history
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "competency");

            migrationBuilder.DropTable(
                name: "interview_feedback");

            migrationBuilder.DropTable(
                name: "interview_history");

            migrationBuilder.DropTable(
                name: "interview_panel");

            migrationBuilder.DropTable(
                name: "interview");
        }
    }
}
