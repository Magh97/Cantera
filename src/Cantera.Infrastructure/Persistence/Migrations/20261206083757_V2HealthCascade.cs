using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2HealthCascade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_health_answer_health_option_option_id",
                table: "health_answer");

            migrationBuilder.DropForeignKey(
                name: "FK_health_answer_health_question_question_id",
                table: "health_answer");

            migrationBuilder.DropForeignKey(
                name: "FK_health_answer_health_questionnaire_questionnaire_id",
                table: "health_answer");

            migrationBuilder.DropForeignKey(
                name: "FK_health_condition_health_option_parent_option_id",
                table: "health_condition");

            migrationBuilder.DropForeignKey(
                name: "FK_health_condition_health_question_parent_question_id",
                table: "health_condition");

            migrationBuilder.DropForeignKey(
                name: "FK_health_procedure_health_rule_rule_id",
                table: "health_procedure");

            migrationBuilder.DropForeignKey(
                name: "FK_health_rule_health_option_option_id",
                table: "health_rule");

            migrationBuilder.DropForeignKey(
                name: "FK_health_rule_health_question_question_id",
                table: "health_rule");

            migrationBuilder.AddForeignKey(
                name: "FK_health_answer_health_option_option_id",
                table: "health_answer",
                column: "option_id",
                principalTable: "health_option",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_health_answer_health_question_question_id",
                table: "health_answer",
                column: "question_id",
                principalTable: "health_question",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_health_answer_health_questionnaire_questionnaire_id",
                table: "health_answer",
                column: "questionnaire_id",
                principalTable: "health_questionnaire",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_health_condition_health_option_parent_option_id",
                table: "health_condition",
                column: "parent_option_id",
                principalTable: "health_option",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_health_condition_health_question_parent_question_id",
                table: "health_condition",
                column: "parent_question_id",
                principalTable: "health_question",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_health_procedure_health_rule_rule_id",
                table: "health_procedure",
                column: "rule_id",
                principalTable: "health_rule",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_health_rule_health_option_option_id",
                table: "health_rule",
                column: "option_id",
                principalTable: "health_option",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_health_rule_health_question_question_id",
                table: "health_rule",
                column: "question_id",
                principalTable: "health_question",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_health_answer_health_option_option_id",
                table: "health_answer");

            migrationBuilder.DropForeignKey(
                name: "FK_health_answer_health_question_question_id",
                table: "health_answer");

            migrationBuilder.DropForeignKey(
                name: "FK_health_answer_health_questionnaire_questionnaire_id",
                table: "health_answer");

            migrationBuilder.DropForeignKey(
                name: "FK_health_condition_health_option_parent_option_id",
                table: "health_condition");

            migrationBuilder.DropForeignKey(
                name: "FK_health_condition_health_question_parent_question_id",
                table: "health_condition");

            migrationBuilder.DropForeignKey(
                name: "FK_health_procedure_health_rule_rule_id",
                table: "health_procedure");

            migrationBuilder.DropForeignKey(
                name: "FK_health_rule_health_option_option_id",
                table: "health_rule");

            migrationBuilder.DropForeignKey(
                name: "FK_health_rule_health_question_question_id",
                table: "health_rule");

            migrationBuilder.AddForeignKey(
                name: "FK_health_answer_health_option_option_id",
                table: "health_answer",
                column: "option_id",
                principalTable: "health_option",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_health_answer_health_question_question_id",
                table: "health_answer",
                column: "question_id",
                principalTable: "health_question",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_health_answer_health_questionnaire_questionnaire_id",
                table: "health_answer",
                column: "questionnaire_id",
                principalTable: "health_questionnaire",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_health_condition_health_option_parent_option_id",
                table: "health_condition",
                column: "parent_option_id",
                principalTable: "health_option",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_health_condition_health_question_parent_question_id",
                table: "health_condition",
                column: "parent_question_id",
                principalTable: "health_question",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_health_procedure_health_rule_rule_id",
                table: "health_procedure",
                column: "rule_id",
                principalTable: "health_rule",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_health_rule_health_option_option_id",
                table: "health_rule",
                column: "option_id",
                principalTable: "health_option",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_health_rule_health_question_question_id",
                table: "health_rule",
                column: "question_id",
                principalTable: "health_question",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
