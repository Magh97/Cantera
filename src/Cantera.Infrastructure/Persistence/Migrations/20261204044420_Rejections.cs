using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rejections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rejection_reason",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    builtin = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rejection_reason", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stage_transition",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason_code = table.Column<string>(type: "text", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stage_transition", x => x.id);
                    table.ForeignKey(
                        name: "FK_stage_transition_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_stage_transition_pipeline_stage_from_stage_id",
                        column: x => x.from_stage_id,
                        principalTable: "pipeline_stage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stage_transition_pipeline_stage_to_stage_id",
                        column: x => x.to_stage_id,
                        principalTable: "pipeline_stage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stage_transition_user_account_actor_id",
                        column: x => x.actor_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "rejection_reason_key",
                table: "rejection_reason",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stage_transition_actor_id",
                table: "stage_transition",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_stage_transition_application_id",
                table: "stage_transition",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "IX_stage_transition_from_stage_id",
                table: "stage_transition",
                column: "from_stage_id");

            migrationBuilder.CreateIndex(
                name: "IX_stage_transition_to_stage_id",
                table: "stage_transition",
                column: "to_stage_id");

            migrationBuilder.CreateIndex(
                name: "stage_transition_history",
                table: "stage_transition",
                columns: new[] { "tenant_id", "application_id", "occurred_at" });

            migrationBuilder.Sql("""
                alter table rejection_reason enable row level security;
                alter table rejection_reason force row level security;
                create policy tenant_isolation on rejection_reason
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table stage_transition enable row level security;
                alter table stage_transition force row level security;
                create policy tenant_isolation on stage_transition
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rejection_reason");

            migrationBuilder.DropTable(
                name: "stage_transition");
        }
    }
}
