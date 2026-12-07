using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2ClientRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // V2-109. The client role reaches the tenants that already exist.
            migrationBuilder.Sql("""
                insert into role (id, tenant_id, key, name, fixed)
                select gen_random_uuid(), tenant.id, 'client', 'Cliente', true
                from tenant
                on conflict (tenant_id, key) do nothing;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("delete from role where key = 'client';");
        }
    }
}
