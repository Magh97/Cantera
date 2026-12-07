using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2SigningAppointment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "signing_appointment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scheduled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_min = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)30),
                    mode = table.Column<string>(type: "text", nullable: false),
                    place = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false, defaultValue: "scheduled"),
                    change_reason = table.Column<string>(type: "text", nullable: true),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_signing_appointment", x => x.id);
                    table.CheckConstraint("signing_appointment_duration_check", "duration_min between 15 and 240");
                    table.CheckConstraint("signing_appointment_mode_check", "mode in ('in_person','phone','video')");
                    table.CheckConstraint("signing_appointment_status_check", "status in ('scheduled','completed','cancelled','superseded')");
                    table.ForeignKey(
                        name: "FK_signing_appointment_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_signing_appointment_user_account_created_by",
                        column: x => x.created_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_signing_appointment_created_by",
                table: "signing_appointment",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "signing_appointment_one_scheduled",
                table: "signing_appointment",
                columns: new[] { "application_id", "status" },
                unique: true,
                filter: "status = 'scheduled'");

            // V2-071. A signing appointment is tenant data like every other table.
            migrationBuilder.Sql("""
                alter table signing_appointment enable row level security;
                alter table signing_appointment force row level security;
                create policy tenant_isolation on signing_appointment
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "signing_appointment");
        }
    }
}
