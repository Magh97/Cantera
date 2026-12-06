using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2ApprovalChain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "request_approver_scope_check",
                table: "request_approver");

            migrationBuilder.DropCheckConstraint(
                name: "request_approval_level_check",
                table: "request_approval");

            migrationBuilder.CreateIndex(
                name: "request_approver_tenant_level",
                table: "request_approver",
                columns: new[] { "tenant_id", "level" },
                unique: true,
                filter: "unit_id is null and organization_id is null");

            migrationBuilder.AddCheckConstraint(
                name: "request_approver_scope_check",
                table: "request_approver",
                sql: "num_nonnulls(organization_id, unit_id) <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "request_approval_level_check",
                table: "request_approval",
                sql: "level between 1 and 10");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "request_approver_tenant_level",
                table: "request_approver");

            migrationBuilder.DropCheckConstraint(
                name: "request_approver_scope_check",
                table: "request_approver");

            migrationBuilder.DropCheckConstraint(
                name: "request_approval_level_check",
                table: "request_approval");

            migrationBuilder.AddCheckConstraint(
                name: "request_approver_scope_check",
                table: "request_approver",
                sql: "(organization_id is null) <> (unit_id is null)");

            migrationBuilder.AddCheckConstraint(
                name: "request_approval_level_check",
                table: "request_approval",
                sql: "level in (1,2)");
        }
    }
}
