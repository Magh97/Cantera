using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2InterviewStage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "stage_id",
                table: "interview",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stage_name",
                table: "interview",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "interview_stage",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    position = table.Column<short>(type: "smallint", nullable: false),
                    required = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_interview_stage", x => x.id);
                    table.CheckConstraint("interview_stage_position_check", "position between 1 and 20");
                    table.ForeignKey(
                        name: "FK_interview_stage_job_template_template_id",
                        column: x => x.template_id,
                        principalTable: "job_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_interview_stage_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_interview_stage_id",
                table: "interview",
                column: "stage_id");

            migrationBuilder.CreateIndex(
                name: "IX_interview_stage_template_id_key",
                table: "interview_stage",
                columns: new[] { "template_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_interview_stage_tenant_id_template_id_position",
                table: "interview_stage",
                columns: new[] { "tenant_id", "template_id", "position" });

            migrationBuilder.AddForeignKey(
                name: "FK_interview_interview_stage_stage_id",
                table: "interview",
                column: "stage_id",
                principalTable: "interview_stage",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // V2-055. The stage catalogue is tenant data like every other table.
            migrationBuilder.Sql("""
                alter table interview_stage enable row level security;
                alter table interview_stage force row level security;
                create policy tenant_isolation on interview_stage
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_interview_interview_stage_stage_id",
                table: "interview");

            migrationBuilder.DropTable(
                name: "interview_stage");

            migrationBuilder.DropIndex(
                name: "IX_interview_stage_id",
                table: "interview");

            migrationBuilder.DropColumn(
                name: "stage_id",
                table: "interview");

            migrationBuilder.DropColumn(
                name: "stage_name",
                table: "interview");
        }
    }
}
