using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2PlacementFee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "client_profile",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fee_percentage = table.Column<decimal>(type: "numeric(5,2)", nullable: false, defaultValue: 15m),
                    contact_name = table.Column<string>(type: "text", nullable: true),
                    contact_email = table.Column<string>(type: "text", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_profile", x => x.id);
                    table.CheckConstraint("client_profile_percentage_check", "fee_percentage between 0 and 100");
                    table.ForeignKey(
                        name: "FK_client_profile_organization_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "placement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vacancy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    salary_monthly = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    fee_percentage = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    fee_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    fee_status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_placement", x => x.id);
                    table.CheckConstraint("placement_fee_status_check", "fee_status in ('pending','paid')");
                    table.CheckConstraint("placement_percentage_check", "fee_percentage between 0 and 100");
                    table.ForeignKey(
                        name: "FK_placement_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_placement_client_submission_submission_id",
                        column: x => x.submission_id,
                        principalTable: "client_submission",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_placement_organization_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "client_profile_organization",
                table: "client_profile",
                column: "organization_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_placement_organization_id",
                table: "placement",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_placement_submission_id",
                table: "placement",
                column: "submission_id");

            migrationBuilder.CreateIndex(
                name: "placement_application",
                table: "placement",
                column: "application_id",
                unique: true);

            // V2-115 and V2-122. Placements and the client profile are tenant data.
            migrationBuilder.Sql("""
                alter table placement enable row level security;
                alter table placement force row level security;
                create policy tenant_isolation on placement
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table client_profile enable row level security;
                alter table client_profile force row level security;
                create policy tenant_isolation on client_profile
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_profile");

            migrationBuilder.DropTable(
                name: "placement");
        }
    }
}
