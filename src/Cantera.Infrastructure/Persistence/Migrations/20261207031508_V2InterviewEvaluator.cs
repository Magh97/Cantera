using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2InterviewEvaluator : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "evaluator_level",
                table: "interview_stage",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddCheckConstraint(
                name: "interview_stage_evaluator_level_check",
                table: "interview_stage",
                sql: "evaluator_level between 1 and 10");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "interview_stage_evaluator_level_check",
                table: "interview_stage");

            migrationBuilder.DropColumn(
                name: "evaluator_level",
                table: "interview_stage");
        }
    }
}
