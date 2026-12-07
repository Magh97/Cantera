using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2Finalist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "finalist",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false, defaultValue: "proposed"),
                    proposed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    proposed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    validated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    validated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejected_by = table.Column<Guid>(type: "uuid", nullable: true),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejection_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_finalist", x => x.id);
                    table.CheckConstraint("finalist_status_check", "status in ('proposed','confirmed','validated','rejected','contracted')");
                    table.ForeignKey(
                        name: "FK_finalist_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_finalist_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_finalist_user_account_confirmed_by",
                        column: x => x.confirmed_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_finalist_user_account_proposed_by",
                        column: x => x.proposed_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_finalist_user_account_rejected_by",
                        column: x => x.rejected_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_finalist_user_account_validated_by",
                        column: x => x.validated_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_finalist_application_id",
                table: "finalist",
                column: "application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_finalist_confirmed_by",
                table: "finalist",
                column: "confirmed_by");

            migrationBuilder.CreateIndex(
                name: "IX_finalist_proposed_by",
                table: "finalist",
                column: "proposed_by");

            migrationBuilder.CreateIndex(
                name: "IX_finalist_rejected_by",
                table: "finalist",
                column: "rejected_by");

            migrationBuilder.CreateIndex(
                name: "IX_finalist_tenant_id",
                table: "finalist",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_finalist_validated_by",
                table: "finalist",
                column: "validated_by");

            // V2-060. The finalist is tenant data like every other table.
            migrationBuilder.Sql("""
                alter table finalist enable row level security;
                alter table finalist force row level security;
                create policy tenant_isolation on finalist
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "finalist");
        }
    }
}
