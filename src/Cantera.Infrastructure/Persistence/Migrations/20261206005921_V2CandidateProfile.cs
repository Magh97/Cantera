using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2CandidateProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "candidate_profile",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    curp_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    curp_ciphertext = table.Column<string>(type: "text", nullable: false),
                    nss_ciphertext = table.Column<string>(type: "text", nullable: false),
                    birth_date = table.Column<DateOnly>(type: "date", nullable: false),
                    street = table.Column<string>(type: "text", nullable: false),
                    exterior_number = table.Column<string>(type: "text", nullable: false),
                    interior_number = table.Column<string>(type: "text", nullable: true),
                    neighborhood = table.Column<string>(type: "text", nullable: false),
                    city = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    postal_code = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    emergency_name = table.Column<string>(type: "text", nullable: false),
                    emergency_relationship = table.Column<string>(type: "text", nullable: false),
                    emergency_phone = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_candidate_profile", x => x.id);
                    table.ForeignKey(
                        name: "FK_candidate_profile_candidate_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_candidate_profile_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_candidate_profile_candidate_id",
                table: "candidate_profile",
                column: "candidate_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_candidate_profile_tenant_id_curp_hash",
                table: "candidate_profile",
                columns: new[] { "tenant_id", "curp_hash" });

            migrationBuilder.Sql("""
                alter table candidate_profile enable row level security;
                alter table candidate_profile force row level security;
                create policy tenant_isolation on candidate_profile
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "candidate_profile");
        }
    }
}
