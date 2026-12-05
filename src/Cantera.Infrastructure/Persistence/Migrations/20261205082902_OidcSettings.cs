using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OidcSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "oidc_client_id",
                table: "tenant_setting",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "oidc_issuer",
                table: "tenant_setting",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "oidc_secret_enc",
                table: "tenant_setting",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "oidc_client_id",
                table: "tenant_setting");

            migrationBuilder.DropColumn(
                name: "oidc_issuer",
                table: "tenant_setting");

            migrationBuilder.DropColumn(
                name: "oidc_secret_enc",
                table: "tenant_setting");
        }
    }
}
