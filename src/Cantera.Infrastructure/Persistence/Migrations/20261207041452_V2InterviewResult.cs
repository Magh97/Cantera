using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2InterviewResult : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "result",
                table: "interview",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "result_note",
                table: "interview",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resulted_at",
                table: "interview",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "resulted_by",
                table: "interview",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_interview_resulted_by",
                table: "interview",
                column: "resulted_by");

            migrationBuilder.AddCheckConstraint(
                name: "interview_result_check",
                table: "interview",
                sql: "result is null or result in ('passed','failed')");

            migrationBuilder.AddForeignKey(
                name: "FK_interview_user_account_resulted_by",
                table: "interview",
                column: "resulted_by",
                principalTable: "user_account",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_interview_user_account_resulted_by",
                table: "interview");

            migrationBuilder.DropIndex(
                name: "IX_interview_resulted_by",
                table: "interview");

            migrationBuilder.DropCheckConstraint(
                name: "interview_result_check",
                table: "interview");

            migrationBuilder.DropColumn(
                name: "result",
                table: "interview");

            migrationBuilder.DropColumn(
                name: "result_note",
                table: "interview");

            migrationBuilder.DropColumn(
                name: "resulted_at",
                table: "interview");

            migrationBuilder.DropColumn(
                name: "resulted_by",
                table: "interview");
        }
    }
}
