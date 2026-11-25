using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantSlugLookup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Sign-in runs before a session exists, so the tenant cannot be read by id.
            // This policy opens exactly one row, the one whose slug the installation
            // declares, and only while app.tenant_slug is set. Everything else on this
            // table still answers to the id policy.
            migrationBuilder.Sql("""
                create policy tenant_slug_lookup on tenant
                  using (slug = nullif(current_setting('app.tenant_slug', true), ''));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop policy tenant_slug_lookup on tenant;");
        }
    }
}
