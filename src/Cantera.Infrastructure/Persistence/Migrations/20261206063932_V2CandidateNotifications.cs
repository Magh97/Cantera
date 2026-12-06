using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2CandidateNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                insert into notification_template (id, tenant_id, key, locale, subject, body)
                select gen_random_uuid(), tenant.id, 'candidate.document.approved', 'es-MX',
                    'Documento aprobado',
                    'Hola {candidato},

                Tu documento {documento} fue aprobado. Revisa tu expediente en {enlace}.

                Cantera'
                from tenant
                where not exists (
                    select 1 from notification_template
                    where tenant_id = tenant.id
                      and key = 'candidate.document.approved'
                      and locale = 'es-MX');

                insert into notification_template (id, tenant_id, key, locale, subject, body)
                select gen_random_uuid(), tenant.id, 'candidate.document.rejected', 'es-MX',
                    'Documento rechazado',
                    'Hola {candidato},

                Tu documento {documento} fue rechazado: {motivo}. Corrige y vuelve a subirlo en {enlace}.

                Cantera'
                from tenant
                where not exists (
                    select 1 from notification_template
                    where tenant_id = tenant.id
                      and key = 'candidate.document.rejected'
                      and locale = 'es-MX');

                insert into notification_template (id, tenant_id, key, locale, subject, body)
                select gen_random_uuid(), tenant.id, 'candidate.documents.missing', 'es-MX',
                    'Documentos pendientes',
                    'Hola {candidato},

                Tu expediente tiene documentos obligatorios pendientes. Revisa la lista en {enlace}.

                Cantera'
                from tenant
                where not exists (
                    select 1 from notification_template
                    where tenant_id = tenant.id
                      and key = 'candidate.documents.missing'
                      and locale = 'es-MX');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                delete from notification_template
                where key in (
                    'candidate.document.approved',
                    'candidate.document.rejected',
                    'candidate.documents.missing')
                  and locale = 'es-MX';
                """);
        }
    }
}
