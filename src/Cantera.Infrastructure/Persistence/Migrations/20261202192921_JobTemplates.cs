using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class JobTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_template",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    salary_min = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    salary_max = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_template", x => x.id);
                    table.CheckConstraint("job_template_salary_band", "salary_max >= salary_min");
                    table.ForeignKey(
                        name: "FK_job_template_org_unit_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_template_position_position_id",
                        column: x => x.position_id,
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_template_user_account_created_by",
                        column: x => x.created_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_template_user_account_updated_by",
                        column: x => x.updated_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_template_responsibility",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<short>(type: "smallint", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_template_responsibility", x => x.id);
                    table.ForeignKey(
                        name: "FK_job_template_responsibility_job_template_template_id",
                        column: x => x.template_id,
                        principalTable: "job_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "job_template_skill",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    required = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_template_skill", x => x.id);
                    table.ForeignKey(
                        name: "FK_job_template_skill_job_template_template_id",
                        column: x => x.template_id,
                        principalTable: "job_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_template_created_by",
                table: "job_template",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_job_template_position_id",
                table: "job_template",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "IX_job_template_tenant_id_name_version",
                table: "job_template",
                columns: new[] { "tenant_id", "name", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_template_tenant_id_position_id",
                table: "job_template",
                columns: new[] { "tenant_id", "position_id" });

            migrationBuilder.CreateIndex(
                name: "IX_job_template_unit_id",
                table: "job_template",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_job_template_updated_by",
                table: "job_template",
                column: "updated_by");

            migrationBuilder.CreateIndex(
                name: "IX_job_template_responsibility_template_id_position",
                table: "job_template_responsibility",
                columns: new[] { "template_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_template_skill_template_id",
                table: "job_template_skill",
                column: "template_id");

            // Tenant isolation on the three catalog tables, enabled and forced like every other.
            migrationBuilder.Sql("""
                alter table job_template enable row level security;
                alter table job_template force row level security;
                create policy tenant_isolation on job_template
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table job_template_responsibility enable row level security;
                alter table job_template_responsibility force row level security;
                create policy tenant_isolation on job_template_responsibility
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table job_template_skill enable row level security;
                alter table job_template_skill force row level security;
                create policy tenant_isolation on job_template_skill
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_template_responsibility");

            migrationBuilder.DropTable(
                name: "job_template_skill");

            migrationBuilder.DropTable(
                name: "job_template");
        }
    }
}
