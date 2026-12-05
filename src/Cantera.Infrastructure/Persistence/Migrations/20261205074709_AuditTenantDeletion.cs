using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditTenantDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AUD-03 and TEN-07. The evidence is still append-only, except for the one transaction
            // that deletes a whole tenant: the platform sets app.allow_audit_delete locally and the
            // trigger lets its rows go. The flag is transaction-scoped and never set by a request.
            migrationBuilder.Sql("""
                create or replace function audit_log_append_only() returns trigger as $$
                begin
                    if tg_op = 'DELETE' and current_setting('app.allow_audit_delete', true) = 'on' then
                        return old;
                    end if;

                    raise exception 'audit_log is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a correcting entry instead of editing the evidence.';
                end;
                $$ language plpgsql;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create or replace function audit_log_append_only() returns trigger as $$
                begin
                    raise exception 'audit_log is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a correcting entry instead of editing the evidence.';
                end;
                $$ language plpgsql;
                """);
        }
    }
}
