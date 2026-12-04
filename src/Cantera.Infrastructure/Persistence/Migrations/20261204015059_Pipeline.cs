using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Pipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pipeline_stage",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    position = table.Column<short>(type: "smallint", nullable: false),
                    sla_days = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)5)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pipeline_stage", x => x.id);
                    table.CheckConstraint("pipeline_stage_kind_check", "kind in ('active','rejected','withdrawn')");
                });

            migrationBuilder.CreateTable(
                name: "application",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vacancy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    current_stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                    current_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    source_channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    screening_result = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false, defaultValue: "active")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application", x => x.id);
                    table.CheckConstraint("application_move_check", "current_stage_id <> previous_stage_id");
                    table.CheckConstraint("application_screening_check", "screening_result in ('passed','failed','unknown')");
                    table.CheckConstraint("application_status_check", "status in ('active','closed')");
                    table.ForeignKey(
                        name: "FK_application_candidate_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_pipeline_stage_current_stage_id",
                        column: x => x.current_stage_id,
                        principalTable: "pipeline_stage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_pipeline_stage_previous_stage_id",
                        column: x => x.previous_stage_id,
                        principalTable: "pipeline_stage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_publication_channel_source_channel_id",
                        column: x => x.source_channel_id,
                        principalTable: "publication_channel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_vacancy_vacancy_id",
                        column: x => x.vacancy_id,
                        principalTable: "vacancy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "application_candidate",
                table: "application",
                columns: new[] { "tenant_id", "candidate_id" });

            migrationBuilder.CreateIndex(
                name: "application_once",
                table: "application",
                columns: new[] { "vacancy_id", "candidate_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "application_pipeline",
                table: "application",
                columns: new[] { "tenant_id", "vacancy_id", "current_stage_id", "current_since" });

            migrationBuilder.CreateIndex(
                name: "application_source",
                table: "application",
                columns: new[] { "tenant_id", "source_channel_id" });

            migrationBuilder.CreateIndex(
                name: "IX_application_candidate_id",
                table: "application",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "IX_application_current_stage_id",
                table: "application",
                column: "current_stage_id");

            migrationBuilder.CreateIndex(
                name: "IX_application_previous_stage_id",
                table: "application",
                column: "previous_stage_id");

            migrationBuilder.CreateIndex(
                name: "IX_application_source_channel_id",
                table: "application",
                column: "source_channel_id");

            migrationBuilder.CreateIndex(
                name: "pipeline_stage_key",
                table: "pipeline_stage",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "pipeline_stage_position",
                table: "pipeline_stage",
                columns: new[] { "tenant_id", "position" },
                unique: true);

            migrationBuilder.Sql("""
                alter table pipeline_stage enable row level security;
                alter table pipeline_stage force row level security;
                create policy tenant_isolation on pipeline_stage
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table application enable row level security;
                alter table application force row level security;
                create policy tenant_isolation on application
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "application");

            migrationBuilder.DropTable(
                name: "pipeline_stage");
        }
    }
}
