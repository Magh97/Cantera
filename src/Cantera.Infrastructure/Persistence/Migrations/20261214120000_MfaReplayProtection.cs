using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S-07. The account remembers the last TOTP step it accepted and the single challenge ticket it
    /// still allows, so a code or a challenge cannot be replayed inside its time window.
    /// </summary>
    [DbContext(typeof(CanteraDbContext))]
    [Migration("20261214120000_MfaReplayProtection")]
    public partial class MfaReplayProtection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "mfa_last_step",
                table: "user_account",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "mfa_challenge_id",
                table: "user_account",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "mfa_challenge_id",
                table: "user_account");

            migrationBuilder.DropColumn(
                name: "mfa_last_step",
                table: "user_account");
        }
    }
}
