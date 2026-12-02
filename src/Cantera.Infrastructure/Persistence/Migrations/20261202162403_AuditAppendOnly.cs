using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AUD-03. The evidence loses its meaning the moment it can be edited, so the refusal
            // lives in the database: no application bug, no well-meaning script and no psql
            // session can rewrite an entry. Truncate is included because it skips row triggers,
            // and a hole that size is not a detail.
            migrationBuilder.Sql("""
                create function audit_log_append_only() returns trigger as $$
                begin
                    raise exception 'audit_log is append-only: % is refused', tg_op
                        using errcode = '42501',
                              hint = 'Record a correcting entry instead of editing the evidence.';
                end;
                $$ language plpgsql;

                create trigger audit_log_no_update
                    before update on audit_log
                    for each row execute function audit_log_append_only();

                create trigger audit_log_no_delete
                    before delete on audit_log
                    for each row execute function audit_log_append_only();

                create trigger audit_log_no_truncate
                    before truncate on audit_log
                    for each statement execute function audit_log_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger if exists audit_log_no_truncate on audit_log;
                drop trigger if exists audit_log_no_delete on audit_log;
                drop trigger if exists audit_log_no_update on audit_log;
                drop function if exists audit_log_append_only();
                """);
        }
    }
}
