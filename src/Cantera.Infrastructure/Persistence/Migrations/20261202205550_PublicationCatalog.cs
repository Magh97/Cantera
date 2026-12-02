using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PublicationCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "publication_channel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    is_builtin = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_publication_channel", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "publication_template",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    title_pattern = table.Column<string>(type: "text", nullable: false),
                    body_template = table.Column<string>(type: "text", nullable: false),
                    character_limit = table.Column<int>(type: "integer", nullable: false),
                    required_fields = table.Column<string>(type: "jsonb", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_publication_template", x => x.id);
                    table.ForeignKey(
                        name: "FK_publication_template_publication_channel_channel_id",
                        column: x => x.channel_id,
                        principalTable: "publication_channel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_publication_channel_tenant_id_key",
                table: "publication_channel",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_publication_template_channel_id",
                table: "publication_template",
                column: "channel_id");

            migrationBuilder.CreateIndex(
                name: "IX_publication_template_tenant_id_channel_id",
                table: "publication_template",
                columns: new[] { "tenant_id", "channel_id" });

            migrationBuilder.CreateIndex(
                name: "IX_publication_template_tenant_id_name",
                table: "publication_template",
                columns: new[] { "tenant_id", "name" });

            migrationBuilder.Sql("""
                alter table publication_channel enable row level security;
                alter table publication_channel force row level security;
                create policy tenant_isolation on publication_channel
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table publication_template enable row level security;
                alter table publication_template force row level security;
                create policy tenant_isolation on publication_template
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "publication_template");

            migrationBuilder.DropTable(
                name: "publication_channel");
        }
    }
}
