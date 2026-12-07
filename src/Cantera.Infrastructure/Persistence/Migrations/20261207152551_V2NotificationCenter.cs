using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class V2NotificationCenter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "in_app_notification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_key = table.Column<string>(type: "text", nullable: false),
                    subject_ref = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_in_app_notification", x => x.id);
                    table.ForeignKey(
                        name: "FK_in_app_notification_user_account_user_id",
                        column: x => x.user_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notification_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    label = table.Column<string>(type: "text", nullable: false),
                    group_name = table.Column<string>(type: "text", nullable: false),
                    in_app = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    email = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_event", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "in_app_notification_inbox",
                table: "in_app_notification",
                columns: new[] { "user_id", "read_at" });

            migrationBuilder.CreateIndex(
                name: "notification_event_key",
                table: "notification_event",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            // V2-083 and V2-086. Both tables are tenant data.
            migrationBuilder.Sql("""
                alter table in_app_notification enable row level security;
                alter table in_app_notification force row level security;
                create policy tenant_isolation on in_app_notification
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table notification_event enable row level security;
                alter table notification_event force row level security;
                create policy tenant_isolation on notification_event
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                insert into notification_event (id, tenant_id, key, label, group_name, in_app, email, active, updated_at)
                select gen_random_uuid(), tenant.id, event.key, event.label, event.group_name, event.in_app, event.email, true, now()
                from tenant
                cross join (values
                    ('request.submitted', 'Solicitud enviada', 'Solicitudes', true, true),
                    ('request.approved', 'Solicitud aprobada', 'Solicitudes', true, true),
                    ('request.rejected', 'Solicitud rechazada', 'Solicitudes', true, true),
                    ('request.assigned', 'Solicitud asignada', 'Solicitudes', true, true),
                    ('intake.received', 'CV recibido', 'Candidatos', true, true),
                    ('application.rejected', 'Postulación rechazada', 'Candidatos', true, true),
                    ('candidate.document.approved', 'Documento aprobado', 'Candidatos', true, true),
                    ('candidate.document.rejected', 'Documento rechazado', 'Candidatos', true, true),
                    ('candidate.documents.missing', 'Documentos pendientes', 'Candidatos', true, true),
                    ('interview.scheduled', 'Entrevista agendada', 'Entrevistas', true, true),
                    ('interview.cancelled', 'Entrevista cancelada', 'Entrevistas', true, true),
                    ('interview.rescheduled', 'Entrevista reprogramada', 'Entrevistas', true, true),
                    ('interview.proposal.proposed', 'Fecha propuesta', 'Entrevistas', true, false),
                    ('interview.proposal.accepted', 'Fecha aceptada', 'Entrevistas', true, true),
                    ('interview.proposal.rejected', 'Fecha rechazada', 'Entrevistas', true, true),
                    ('finalist.proposed', 'Finalista propuesto', 'Finalista', true, false),
                    ('finalist.validated', 'Finalista validado', 'Finalista', true, true),
                    ('signing.scheduled', 'Cita de firma agendada', 'Contrato', true, true),
                    ('signing.rescheduled', 'Cita de firma reprogramada', 'Contrato', true, true),
                    ('signing.cancelled', 'Cita de firma cancelada', 'Contrato', true, true),
                    ('contract.registered', 'Contrato registrado', 'Contrato', true, true),
                    ('contract.ended', 'Contrato temporal terminado', 'Contrato', true, true),
                    ('offer.extended', 'Oferta extendida', 'Cierre', true, true),
                    ('offer.expired', 'Oferta vencida', 'Cierre', true, true),
                    ('termination.cancelled', 'Baja cancelada', 'Cierre', true, true),
                    ('termination.rescheduled', 'Baja reprogramada', 'Cierre', true, true)
                ) as event(key, label, group_name, in_app, email)
                on conflict (tenant_id, key) do nothing;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "in_app_notification");

            migrationBuilder.DropTable(
                name: "notification_event");
        }
    }
}
