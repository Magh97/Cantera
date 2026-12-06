using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2ProcessEvent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "process_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: true),
                    entity = table.Column<string>(type: "text", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_role = table.Column<string>(type: "text", nullable: true),
                    data = table.Column<string>(type: "jsonb", nullable: true),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_process_event", x => x.id);
                    table.ForeignKey(
                        name: "FK_process_event_organization_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organization",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_process_event_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_process_event_organization_id",
                table: "process_event",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "IX_process_event_tenant_id_entity_entity_id_occurred_at",
                table: "process_event",
                columns: new[] { "tenant_id", "entity", "entity_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_process_event_tenant_id_occurred_at",
                table: "process_event",
                columns: new[] { "tenant_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_process_event_tenant_id_organization_id_occurred_at",
                table: "process_event",
                columns: new[] { "tenant_id", "organization_id", "occurred_at" });

            migrationBuilder.Sql("""
                alter table process_event enable row level security;
                alter table process_event force row level security;
                create policy tenant_isolation on process_event
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                -- V2-010. The timeline is evidence of what happened; an update would rewrite history,
                -- so the database refuses it the same way it refuses an edit to the audit log.
                create function process_event_append_only() returns trigger as $$
                begin
                    raise exception 'process_event is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a new event instead of editing the timeline.';
                end;
                $$ language plpgsql;

                create trigger process_event_no_update
                    before update on process_event
                    for each row execute function process_event_append_only();

                create trigger process_event_no_delete
                    before delete on process_event
                    for each row execute function process_event_append_only();

                create trigger process_event_no_truncate
                    before truncate on process_event
                    for each statement execute function process_event_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger if exists process_event_no_truncate on process_event;
                drop trigger if exists process_event_no_delete on process_event;
                drop trigger if exists process_event_no_update on process_event;
                drop function if exists process_event_append_only();
                """);

            migrationBuilder.DropTable(
                name: "process_event");
        }
    }
}
