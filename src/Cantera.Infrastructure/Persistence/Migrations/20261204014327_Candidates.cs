using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Candidates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "candidate",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: true),
                    source_channel_id = table.Column<Guid>(type: "uuid", nullable: true),
                    blocked = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    anonymized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_candidate", x => x.id);
                    table.ForeignKey(
                        name: "FK_candidate_publication_channel_source_channel_id",
                        column: x => x.source_channel_id,
                        principalTable: "publication_channel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "candidate_consent",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notice_version = table.Column<string>(type: "text", nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    evidence = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_candidate_consent", x => x.id);
                    table.ForeignKey(
                        name: "FK_candidate_consent_candidate_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "candidate_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_candidate_event", x => x.id);
                    table.ForeignKey(
                        name: "FK_candidate_event_candidate_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_candidate_event_user_account_actor_id",
                        column: x => x.actor_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_intake_candidate_id",
                table: "intake",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "candidate_email",
                table: "candidate",
                columns: new[] { "tenant_id", "email" },
                unique: true,
                filter: "anonymized_at is null");

            migrationBuilder.CreateIndex(
                name: "IX_candidate_source_channel_id",
                table: "candidate",
                column: "source_channel_id");

            migrationBuilder.CreateIndex(
                name: "candidate_consent_version",
                table: "candidate_consent",
                columns: new[] { "candidate_id", "notice_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "candidate_event_timeline",
                table: "candidate_event",
                columns: new[] { "tenant_id", "candidate_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_candidate_event_actor_id",
                table: "candidate_event",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_candidate_event_candidate_id",
                table: "candidate_event",
                column: "candidate_id");

            migrationBuilder.AddForeignKey(
                name: "FK_intake_candidate_candidate_id",
                table: "intake",
                column: "candidate_id",
                principalTable: "candidate",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                alter table candidate enable row level security;
                alter table candidate force row level security;
                create policy tenant_isolation on candidate
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table candidate_consent enable row level security;
                alter table candidate_consent force row level security;
                create policy tenant_isolation on candidate_consent
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table candidate_event enable row level security;
                alter table candidate_event force row level security;
                create policy tenant_isolation on candidate_event
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_intake_candidate_candidate_id",
                table: "intake");

            migrationBuilder.DropTable(
                name: "candidate_consent");

            migrationBuilder.DropTable(
                name: "candidate_event");

            migrationBuilder.DropTable(
                name: "candidate");

            migrationBuilder.DropIndex(
                name: "IX_intake_candidate_id",
                table: "intake");
        }
    }
}
