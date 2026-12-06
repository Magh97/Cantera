using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2RequestModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "headcount_request_kind_check",
                table: "headcount_request");

            migrationBuilder.AddColumn<Guid>(
                name: "extends_request_id",
                table: "headcount_request",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "scheduled_at",
                table: "headcount_request",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sent_at",
                table: "headcount_request",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "temporary_end_date",
                table: "headcount_request",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "terminates_employee_id",
                table: "headcount_request",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "termination_date",
                table: "headcount_request",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "termination_kind",
                table: "headcount_request",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "request_approver",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    level = table.Column<short>(type: "smallint", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_request_approver", x => x.id);
                    table.CheckConstraint("request_approver_level_check", "level between 1 and 10");
                    table.CheckConstraint("request_approver_scope_check", "(organization_id is null) <> (unit_id is null)");
                    table.ForeignKey(
                        name: "FK_request_approver_org_unit_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_request_approver_organization_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_request_approver_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_request_approver_user_account_user_id",
                        column: x => x.user_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_extends_request_id",
                table: "headcount_request",
                column: "extends_request_id");

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_terminates_employee_id",
                table: "headcount_request",
                column: "terminates_employee_id");

            migrationBuilder.AddCheckConstraint(
                name: "headcount_request_kind_check",
                table: "headcount_request",
                sql: "kind in ('new','replacement','temporary','extension','termination')");

            migrationBuilder.AddCheckConstraint(
                name: "headcount_request_termination_kind_check",
                table: "headcount_request",
                sql: "termination_kind is null or termination_kind in ('voluntary','involuntary')");

            migrationBuilder.CreateIndex(
                name: "IX_request_approver_organization_id",
                table: "request_approver",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_request_approver_tenant_id_level_active",
                table: "request_approver",
                columns: new[] { "tenant_id", "level", "active" });

            migrationBuilder.CreateIndex(
                name: "IX_request_approver_unit_id",
                table: "request_approver",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_request_approver_user_id",
                table: "request_approver",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "request_approver_organization_level",
                table: "request_approver",
                columns: new[] { "tenant_id", "organization_id", "level" },
                unique: true,
                filter: "organization_id is not null");

            migrationBuilder.CreateIndex(
                name: "request_approver_unit_level",
                table: "request_approver",
                columns: new[] { "tenant_id", "unit_id", "level" },
                unique: true,
                filter: "unit_id is not null");

            migrationBuilder.AddForeignKey(
                name: "FK_headcount_request_employee_terminates_employee_id",
                table: "headcount_request",
                column: "terminates_employee_id",
                principalTable: "employee",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_headcount_request_headcount_request_extends_request_id",
                table: "headcount_request",
                column: "extends_request_id",
                principalTable: "headcount_request",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // V2-041. The approver catalogue is tenant data like every other table.
            migrationBuilder.Sql("""
                alter table request_approver enable row level security;
                alter table request_approver force row level security;
                create policy tenant_isolation on request_approver
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_headcount_request_employee_terminates_employee_id",
                table: "headcount_request");

            migrationBuilder.DropForeignKey(
                name: "FK_headcount_request_headcount_request_extends_request_id",
                table: "headcount_request");

            migrationBuilder.DropTable(
                name: "request_approver");

            migrationBuilder.DropIndex(
                name: "IX_headcount_request_extends_request_id",
                table: "headcount_request");

            migrationBuilder.DropIndex(
                name: "IX_headcount_request_terminates_employee_id",
                table: "headcount_request");

            migrationBuilder.DropCheckConstraint(
                name: "headcount_request_kind_check",
                table: "headcount_request");

            migrationBuilder.DropCheckConstraint(
                name: "headcount_request_termination_kind_check",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "extends_request_id",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "scheduled_at",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "sent_at",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "temporary_end_date",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "terminates_employee_id",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "termination_date",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "termination_kind",
                table: "headcount_request");

            migrationBuilder.AddCheckConstraint(
                name: "headcount_request_kind_check",
                table: "headcount_request",
                sql: "kind in ('new','replacement')");
        }
    }
}
