using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2UnitLead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "org_unit",
                type: "text",
                nullable: false,
                defaultValue: "department");

            migrationBuilder.AddColumn<Guid>(
                name: "manager_employee_id",
                table: "org_unit",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "organization_id",
                table: "org_unit",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_org_unit_manager_employee_id",
                table: "org_unit",
                column: "manager_employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_org_unit_organization_id",
                table: "org_unit",
                column: "organization_id");

            migrationBuilder.AddCheckConstraint(
                name: "org_unit_kind_check",
                table: "org_unit",
                sql: "kind in ('direction', 'management', 'department', 'area')");

            migrationBuilder.AddForeignKey(
                name: "FK_org_unit_employee_manager_employee_id",
                table: "org_unit",
                column: "manager_employee_id",
                principalTable: "employee",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_org_unit_organization_organization_id",
                table: "org_unit",
                column: "organization_id",
                principalTable: "organization",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_org_unit_employee_manager_employee_id",
                table: "org_unit");

            migrationBuilder.DropForeignKey(
                name: "FK_org_unit_organization_organization_id",
                table: "org_unit");

            migrationBuilder.DropIndex(
                name: "IX_org_unit_manager_employee_id",
                table: "org_unit");

            migrationBuilder.DropIndex(
                name: "IX_org_unit_organization_id",
                table: "org_unit");

            migrationBuilder.DropCheckConstraint(
                name: "org_unit_kind_check",
                table: "org_unit");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "org_unit");

            migrationBuilder.DropColumn(
                name: "manager_employee_id",
                table: "org_unit");

            migrationBuilder.DropColumn(
                name: "organization_id",
                table: "org_unit");
        }
    }
}
