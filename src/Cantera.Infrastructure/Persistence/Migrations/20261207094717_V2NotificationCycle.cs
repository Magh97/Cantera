using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2NotificationCycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // V2-081. The tenants that already exist get the six notices of the cycle.
            migrationBuilder.Sql("""
                insert into notification_template (id, tenant_id, key, locale, subject, body, active)
                select gen_random_uuid(), tenant.id, template.key, 'es-MX', template.subject, template.body, true
                from tenant
                cross join (values
                    ('signing.scheduled', 'Cita de firma para {puesto}', E'Hola {candidato},\n\nTu cita de firma para {puesto} quedó agendada para {fecha}.\n\nCantera'),
                    ('signing.rescheduled', 'Cita de firma reprogramada', E'Hola {candidato},\n\nTu cita de firma para {puesto} se movió a {fecha}.\n\nCantera'),
                    ('signing.cancelled', 'Cita de firma cancelada', E'Hola {candidato},\n\nTu cita de firma para {puesto} fue cancelada: {motivo}.\n\nCantera'),
                    ('contract.ended', 'Fin de tu contrato temporal', E'Hola {candidato},\n\nTu contrato temporal terminó el {fecha}. Gracias por tu trabajo.\n\nCantera'),
                    ('termination.cancelled', 'Baja cancelada', E'La baja de la solicitud {folio} fue cancelada: {motivo}.\n\nCantera'),
                    ('termination.rescheduled', 'Baja reprogramada', E'La baja de la solicitud {folio} se movió al {fecha}: {motivo}.\n\nCantera')
                ) as template(key, subject, body)
                on conflict (tenant_id, key, locale) do nothing;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                delete from notification_template
                where key in (
                    'signing.scheduled', 'signing.rescheduled', 'signing.cancelled',
                    'contract.ended', 'termination.cancelled', 'termination.rescheduled');
                """);
        }
    }
}
