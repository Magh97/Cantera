using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RequestFolios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The counter the folio allocator upserts: one bucket per tenant, kind and year.
            migrationBuilder.Sql("""
                create table request_folio_counter (
                    tenant_id uuid not null references tenant(id) on delete cascade,
                    kind text not null,
                    year integer not null,
                    next_number integer not null default 1,
                    constraint pk_request_folio_counter primary key (tenant_id, kind, year),
                    constraint request_folio_counter_next_check check (next_number >= 1)
                );

                alter table request_folio_counter enable row level security;
                alter table request_folio_counter force row level security;
                create policy tenant_isolation on request_folio_counter
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                -- One statement allocates and formats: the row lock of the upsert is the
                -- serialization point, so two requests created at the same instant cannot share a
                -- folio. The prefix names the kind, never the status: a draft replacement is REP.
                create function next_request_folio(p_tenant uuid, p_kind text, p_year integer)
                returns text
                language plpgsql
                as $$
                declare
                    allocated integer;
                begin
                    insert into request_folio_counter (tenant_id, kind, year, next_number)
                    values (p_tenant, p_kind, p_year, 1)
                    on conflict (tenant_id, kind, year)
                    do update set next_number = request_folio_counter.next_number + 1
                    returning next_number into allocated;

                    return case p_kind
                        when 'new' then 'NVA'
                        when 'replacement' then 'REP'
                        when 'temporary' then 'TMP'
                        when 'extension' then 'EXT'
                        when 'termination' then 'TER'
                        else 'SOL'
                    end || '-' || p_year || '-' || lpad(allocated::text, 8, '0');
                end
                $$;
                """);

            migrationBuilder.AddColumn<string>(
                name: "folio",
                table: "headcount_request",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            // Existing requests get a folio in creation order, one sequence per tenant, kind and year.
            migrationBuilder.Sql("""
                with numbered as (
                    select id,
                           kind,
                           extract(year from created_at)::int as y,
                           row_number() over (
                               partition by tenant_id, kind, extract(year from created_at)
                               order by created_at, id
                           ) as n
                    from headcount_request
                )
                update headcount_request r
                   set folio = case n.kind
                         when 'new' then 'NVA'
                         when 'replacement' then 'REP'
                         when 'temporary' then 'TMP'
                         when 'extension' then 'EXT'
                         when 'termination' then 'TER'
                         else 'SOL'
                       end || '-' || n.y || '-' || lpad(n.n::text, 8, '0')
                  from numbered n
                 where n.id = r.id;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "folio",
                table: "headcount_request",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_tenant_id_folio",
                table: "headcount_request",
                columns: new[] { "tenant_id", "folio" },
                unique: true);

            // The next allocation continues after the highest number the backfill used.
            migrationBuilder.Sql("""
                insert into request_folio_counter (tenant_id, kind, year, next_number)
                select tenant_id, kind, extract(year from created_at)::int, count(*) + 1
                from headcount_request
                group by tenant_id, kind, extract(year from created_at)::int;

                -- A request written by SQL, a seed or an import gets its folio from the same function.
                create function assign_request_folio() returns trigger
                language plpgsql
                as $$
                begin
                    if new.folio is null or new.folio = '' then
                        new.folio := next_request_folio(
                            new.tenant_id, new.kind, extract(year from new.created_at)::int);
                    end if;

                    return new;
                end
                $$;

                create trigger headcount_request_folio
                before insert on headcount_request
                for each row execute function assign_request_folio();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger if exists headcount_request_folio on headcount_request;
                drop function if exists assign_request_folio();
                drop function if exists next_request_folio(uuid, text, integer);
                """);

            migrationBuilder.DropIndex(
                name: "IX_headcount_request_tenant_id_folio",
                table: "headcount_request");

            migrationBuilder.DropColumn(
                name: "folio",
                table: "headcount_request");

            migrationBuilder.Sql("drop table request_folio_counter;");
        }
    }
}
