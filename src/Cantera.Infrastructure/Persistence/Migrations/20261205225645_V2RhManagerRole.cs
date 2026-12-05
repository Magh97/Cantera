using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2RhManagerRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                insert into role (id, tenant_id, key, name, fixed)
                select gen_random_uuid(), tenant.id, 'rh_manager', 'Gerente de RH', true
                  from tenant
                 where not exists (
                    select 1 from role
                     where role.tenant_id = tenant.id
                       and role.key = 'rh_manager');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                delete from role
                 where key = 'rh_manager'
                   and not exists (
                    select 1 from user_role where user_role.role_id = role.id);
                """);
        }
    }
}
