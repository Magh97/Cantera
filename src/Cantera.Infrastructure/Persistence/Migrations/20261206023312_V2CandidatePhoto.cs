using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2CandidatePhoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "photo_file_id",
                table: "candidate_profile",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_candidate_profile_photo_file_id",
                table: "candidate_profile",
                column: "photo_file_id");

            migrationBuilder.AddForeignKey(
                name: "FK_candidate_profile_stored_file_photo_file_id",
                table: "candidate_profile",
                column: "photo_file_id",
                principalTable: "stored_file",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_candidate_profile_stored_file_photo_file_id",
                table: "candidate_profile");

            migrationBuilder.DropIndex(
                name: "IX_candidate_profile_photo_file_id",
                table: "candidate_profile");

            migrationBuilder.DropColumn(
                name: "photo_file_id",
                table: "candidate_profile");
        }
    }
}
