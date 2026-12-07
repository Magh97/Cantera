using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2AgingAlert : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // V2-099. The aging alert is in-app only; the existing tenants get the event row.
            migrationBuilder.Sql("""
                insert into notification_event (id, tenant_id, key, label, group_name, in_app, email, active, updated_at)
                select gen_random_uuid(), tenant.id, 'aging.overdue', 'Postulación vencida', 'Tiempos', true, false, true, now()
                from tenant
                on conflict (tenant_id, key) do nothing;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("delete from notification_event where key = 'aging.overdue';");
        }
    }
}
