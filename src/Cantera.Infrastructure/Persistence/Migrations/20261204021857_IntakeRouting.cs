using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntakeRouting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_channel_id",
                table: "intake",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_intake_source_channel_id",
                table: "intake",
                column: "source_channel_id");

            migrationBuilder.AddForeignKey(
                name: "FK_intake_publication_channel_source_channel_id",
                table: "intake",
                column: "source_channel_id",
                principalTable: "publication_channel",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_intake_publication_channel_source_channel_id",
                table: "intake");

            migrationBuilder.DropIndex(
                name: "IX_intake_source_channel_id",
                table: "intake");

            migrationBuilder.DropColumn(
                name: "source_channel_id",
                table: "intake");
        }
    }
}
