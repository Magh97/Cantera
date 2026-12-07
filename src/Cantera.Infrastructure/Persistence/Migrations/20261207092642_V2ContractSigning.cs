using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2ContractSigning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "scheduled_termination_date",
                table: "employee",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "scheduled_termination_reason",
                table: "employee",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "scheduled_termination_type",
                table: "employee",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "contract_template_id",
                table: "contract",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "end_date",
                table: "contract",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_contract_contract_template_id",
                table: "contract",
                column: "contract_template_id");

            migrationBuilder.AddCheckConstraint(
                name: "contract_end_check",
                table: "contract",
                sql: "end_date is null or (contract_type = 'temporary' and end_date > start_date)");

            migrationBuilder.AddForeignKey(
                name: "FK_contract_contract_template_contract_template_id",
                table: "contract",
                column: "contract_template_id",
                principalTable: "contract_template",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_contract_contract_template_contract_template_id",
                table: "contract");

            migrationBuilder.DropIndex(
                name: "IX_contract_contract_template_id",
                table: "contract");

            migrationBuilder.DropCheckConstraint(
                name: "contract_end_check",
                table: "contract");

            migrationBuilder.DropColumn(
                name: "scheduled_termination_date",
                table: "employee");

            migrationBuilder.DropColumn(
                name: "scheduled_termination_reason",
                table: "employee");

            migrationBuilder.DropColumn(
                name: "scheduled_termination_type",
                table: "employee");

            migrationBuilder.DropColumn(
                name: "contract_template_id",
                table: "contract");

            migrationBuilder.DropColumn(
                name: "end_date",
                table: "contract");
        }
    }
}
