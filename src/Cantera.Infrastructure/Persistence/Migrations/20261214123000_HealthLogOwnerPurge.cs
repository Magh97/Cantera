using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S-10. The append-only triggers no longer trust a session GUC: any session with the
    /// application role could set it and erase the health or audit evidence. DELETE is allowed only
    /// to the role that owns the table, which is the owner connection the platform deletion command
    /// and the development reset use; `cantera_app` cannot delete even if it sets the old flags.
    /// </summary>
    [DbContext(typeof(CanteraDbContext))]
    [Migration("20261214123000_HealthLogOwnerPurge")]
    public partial class HealthLogOwnerPurge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create or replace function health_log_append_only() returns trigger as $$
                declare
                    table_owner name;
                begin
                    if tg_op = 'DELETE' then
                        select r.rolname into table_owner
                          from pg_class c
                          join pg_roles r on r.oid = c.relowner
                         where c.oid = tg_relid;

                        if current_user = table_owner then
                            return old;
                        end if;
                    end if;

                    raise exception 'health log is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a new entry instead of editing the history.';
                end;
                $$ language plpgsql;

                create or replace function audit_log_append_only() returns trigger as $$
                declare
                    table_owner name;
                begin
                    if tg_op = 'DELETE' then
                        select r.rolname into table_owner
                          from pg_class c
                          join pg_roles r on r.oid = c.relowner
                         where c.oid = tg_relid;

                        if current_user = table_owner then
                            return old;
                        end if;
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
                create or replace function health_log_append_only() returns trigger as $$
                begin
                    if tg_op = 'DELETE'
                        and coalesce(current_setting('app.allow_health_delete', true), '') = 'on' then
                        return old;
                    end if;

                    raise exception 'health log is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a new entry instead of editing the history.';
                end;
                $$ language plpgsql;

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
    }
}
