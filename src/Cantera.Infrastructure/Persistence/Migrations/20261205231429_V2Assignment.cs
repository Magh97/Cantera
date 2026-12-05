using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2Assignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "request_assignment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recruiter_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_by = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_request_assignment", x => x.id);
                    table.ForeignKey(
                        name: "FK_request_assignment_headcount_request_request_id",
                        column: x => x.request_id,
                        principalTable: "headcount_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_request_assignment_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_request_assignment_user_account_assigned_by",
                        column: x => x.assigned_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_request_assignment_user_account_recruiter_user_id",
                        column: x => x.recruiter_user_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_request_assignment_assigned_by",
                table: "request_assignment",
                column: "assigned_by");

            migrationBuilder.CreateIndex(
                name: "IX_request_assignment_recruiter_user_id",
                table: "request_assignment",
                column: "recruiter_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_request_assignment_request_id",
                table: "request_assignment",
                column: "request_id",
                unique: true,
                filter: "active");

            migrationBuilder.CreateIndex(
                name: "IX_request_assignment_tenant_id_recruiter_user_id",
                table: "request_assignment",
                columns: new[] { "tenant_id", "recruiter_user_id" });

            migrationBuilder.Sql("""
                alter table request_assignment enable row level security;
                alter table request_assignment force row level security;
                create policy tenant_isolation on request_assignment
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "request_assignment");
        }
    }
}
