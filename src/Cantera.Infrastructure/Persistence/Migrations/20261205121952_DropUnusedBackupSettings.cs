using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropUnusedBackupSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "backup_destination",
                table: "tenant_setting");

            migrationBuilder.DropColumn(
                name: "backup_hour",
                table: "tenant_setting");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "backup_destination",
                table: "tenant_setting",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "backup_hour",
                table: "tenant_setting",
                type: "smallint",
                nullable: false,
                defaultValue: (short)2);
        }
    }
}
