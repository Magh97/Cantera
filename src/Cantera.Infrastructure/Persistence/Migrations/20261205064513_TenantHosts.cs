using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantHosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_host",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    host = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_host", x => x.id);
                    table.ForeignKey(
                        name: "FK_tenant_host_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_host_host",
                table: "tenant_host",
                column: "host",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_host_tenant_id",
                table: "tenant_host",
                column: "tenant_id");

            migrationBuilder.Sql("""
                alter table tenant_host enable row level security;
                alter table tenant_host force row level security;

                create policy tenant_isolation on tenant_host
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                -- Before a session exists the host is the only thing the request carries. This
                -- policy allows exactly the row whose host was set for the lookup transaction.
                create policy host_lookup on tenant_host for select
                  using (host = nullif(current_setting('app.host', true), ''));

                alter table tenant_host add constraint tenant_host_host_check
                  check (host = lower(host) and host <> '');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_host");
        }
    }
}
