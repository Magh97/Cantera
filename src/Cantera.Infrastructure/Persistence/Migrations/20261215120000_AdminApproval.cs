using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// G3. Destructive administrator actions wait for a second administrator. One pending request
    /// per action and target, tenant-isolated like every other table.
    /// </summary>
    public partial class AdminApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "admin_approval",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_approval", x => x.id);
                    table.ForeignKey(
                        name: "FK_admin_approval_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_admin_approval_user_account_decided_by",
                        column: x => x.decided_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_admin_approval_user_account_requested_by",
                        column: x => x.requested_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_admin_approval_decided_by",
                table: "admin_approval",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "IX_admin_approval_requested_by",
                table: "admin_approval",
                column: "requested_by");

            migrationBuilder.CreateIndex(
                name: "IX_admin_approval_tenant_id_action_target_id_status",
                table: "admin_approval",
                columns: new[] { "tenant_id", "action", "target_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_admin_approval_tenant_id_status_requested_at",
                table: "admin_approval",
                columns: new[] { "tenant_id", "status", "requested_at" });

            migrationBuilder.Sql("""
                create unique index admin_approval_pending_ix
                    on admin_approval (tenant_id, action, target_id)
                    where status = 'pending';

                alter table admin_approval enable row level security;
                alter table admin_approval force row level security;
                create policy tenant_isolation on admin_approval
                    using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_approval");
        }
    }
}
