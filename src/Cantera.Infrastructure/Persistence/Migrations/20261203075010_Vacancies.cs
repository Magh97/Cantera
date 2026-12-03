using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Vacancies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vacancy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_version = table.Column<int>(type: "integer", nullable: false),
                    template_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    openings = table.Column<short>(type: "smallint", nullable: false),
                    filled_count = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    visibility = table.Column<string>(type: "text", nullable: false, defaultValue: "external"),
                    status = table.Column<string>(type: "text", nullable: false, defaultValue: "open"),
                    target_date = table.Column<DateOnly>(type: "date", nullable: true),
                    closed_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vacancy", x => x.id);
                    table.CheckConstraint("vacancy_openings_check", "openings >= 0");
                    table.CheckConstraint("vacancy_status_check", "status in ('open','paused','closed_filled','closed_abandoned')");
                    table.CheckConstraint("vacancy_visibility_check", "visibility in ('internal','external')");
                    table.ForeignKey(
                        name: "FK_vacancy_headcount_request_request_id",
                        column: x => x.request_id,
                        principalTable: "headcount_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_vacancy_job_template_template_id",
                        column: x => x.template_id,
                        principalTable: "job_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_vacancy_org_unit_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_vacancy_position_position_id",
                        column: x => x.position_id,
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vacancy_channel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vacancy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    publication_template_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vacancy_channel", x => x.id);
                    table.ForeignKey(
                        name: "FK_vacancy_channel_publication_channel_channel_id",
                        column: x => x.channel_id,
                        principalTable: "publication_channel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_vacancy_channel_publication_template_publication_template_id",
                        column: x => x.publication_template_id,
                        principalTable: "publication_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_vacancy_channel_vacancy_vacancy_id",
                        column: x => x.vacancy_id,
                        principalTable: "vacancy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "publication_record",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vacancy_channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    url = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false, defaultValue: 0m),
                    recorded_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_publication_record", x => x.id);
                    table.CheckConstraint("publication_record_status_check", "status in ('published','paused','closed')");
                    table.CheckConstraint("publication_record_url_check", "status <> 'published' or url is not null");
                    table.ForeignKey(
                        name: "FK_publication_record_user_account_recorded_by",
                        column: x => x.recorded_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_publication_record_vacancy_channel_vacancy_channel_id",
                        column: x => x.vacancy_channel_id,
                        principalTable: "vacancy_channel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_publication_record_recorded_by",
                table: "publication_record",
                column: "recorded_by");

            migrationBuilder.CreateIndex(
                name: "IX_publication_record_tenant_id_vacancy_channel_id",
                table: "publication_record",
                columns: new[] { "tenant_id", "vacancy_channel_id" });

            migrationBuilder.CreateIndex(
                name: "IX_publication_record_vacancy_channel_id",
                table: "publication_record",
                column: "vacancy_channel_id");

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_position_id",
                table: "vacancy",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_request_id",
                table: "vacancy",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_template_id",
                table: "vacancy",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_unit_id",
                table: "vacancy",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "vacancy_open",
                table: "vacancy",
                columns: new[] { "tenant_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_channel_channel_id",
                table: "vacancy_channel",
                column: "channel_id");

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_channel_publication_template_id",
                table: "vacancy_channel",
                column: "publication_template_id");

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_channel_tenant_id_channel_id",
                table: "vacancy_channel",
                columns: new[] { "tenant_id", "channel_id" });

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_channel_vacancy_id_channel_id",
                table: "vacancy_channel",
                columns: new[] { "vacancy_id", "channel_id" },
                unique: true);

            migrationBuilder.Sql("""
                alter table vacancy enable row level security;
                alter table vacancy force row level security;
                create policy tenant_isolation on vacancy
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table vacancy_channel enable row level security;
                alter table vacancy_channel force row level security;
                create policy tenant_isolation on vacancy_channel
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table publication_record enable row level security;
                alter table publication_record force row level security;
                create policy tenant_isolation on publication_record
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "publication_record");

            migrationBuilder.DropTable(
                name: "vacancy_channel");

            migrationBuilder.DropTable(
                name: "vacancy");
        }
    }
}
