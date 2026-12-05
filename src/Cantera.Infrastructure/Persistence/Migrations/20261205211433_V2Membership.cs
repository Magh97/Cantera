using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2Membership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "organization_membership",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organization_membership", x => x.id);
                    table.ForeignKey(
                        name: "FK_organization_membership_organization_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_organization_membership_role_role_id",
                        column: x => x.role_id,
                        principalTable: "role",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_organization_membership_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_organization_membership_user_account_user_id",
                        column: x => x.user_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_organization_membership_organization_id_user_id_role_id",
                table: "organization_membership",
                columns: new[] { "organization_id", "user_id", "role_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_organization_membership_role_id",
                table: "organization_membership",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "IX_organization_membership_tenant_id_user_id",
                table: "organization_membership",
                columns: new[] { "tenant_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_organization_membership_user_id",
                table: "organization_membership",
                column: "user_id");

            migrationBuilder.Sql("""
                alter table organization_membership enable row level security;
                alter table organization_membership force row level security;
                create policy tenant_isolation on organization_membership
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "organization_membership");
        }
    }
}
