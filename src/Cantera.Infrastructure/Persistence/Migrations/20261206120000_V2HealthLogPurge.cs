using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// V2-040. The access and procedure logs stay append-only for every request, but a tenant
    /// deletion has to remove them with the rest of the tenant. The session flag that already
    /// covers the audit log now covers these two, and only the deletion transaction sets it.
    /// </summary>
    [DbContext(typeof(CanteraDbContext))]
    [Migration("20261206120000_V2HealthLogPurge")]
    public partial class V2HealthLogPurge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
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
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create or replace function health_log_append_only() returns trigger as $$
                begin
                    raise exception 'health log is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a new entry instead of editing the history.';
                end;
                $$ language plpgsql;
                """);
        }
    }
}
