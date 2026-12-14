using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VacancyFolios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                -- The vacancy folio shares the request counter table: one bucket per tenant and year,
                -- with kind 'vacancy'. The upsert is the serialization point.
                create function next_vacancy_folio(p_tenant uuid, p_year integer)
                returns text
                language plpgsql
                as $$
                declare
                    allocated integer;
                begin
                    insert into request_folio_counter (tenant_id, kind, year, next_number)
                    values (p_tenant, 'vacancy', p_year, 1)
                    on conflict (tenant_id, kind, year)
                    do update set next_number = request_folio_counter.next_number + 1
                    returning next_number into allocated;

                    return 'VAC-' || p_year || '-' || lpad(allocated::text, 8, '0');
                end
                $$;
                """);

            migrationBuilder.AddColumn<string>(
                name: "folio",
                table: "vacancy",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            // Existing vacancies get a folio in creation order, one sequence per tenant and year.
            migrationBuilder.Sql("""
                with numbered as (
                    select id,
                           extract(year from created_at)::int as y,
                           row_number() over (
                               partition by tenant_id, extract(year from created_at)
                               order by created_at, id
                           ) as n
                    from vacancy
                )
                update vacancy v
                   set folio = 'VAC-' || n.y || '-' || lpad(n.n::text, 8, '0')
                  from numbered n
                 where n.id = v.id;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "folio",
                table: "vacancy",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_vacancy_tenant_id_folio",
                table: "vacancy",
                columns: new[] { "tenant_id", "folio" },
                unique: true);

            migrationBuilder.Sql("""
                insert into request_folio_counter (tenant_id, kind, year, next_number)
                select tenant_id, 'vacancy', extract(year from created_at)::int, count(*) + 1
                from vacancy
                group by tenant_id, extract(year from created_at)::int;

                create function assign_vacancy_folio() returns trigger
                language plpgsql
                as $$
                begin
                    if new.folio is null or new.folio = '' then
                        new.folio := next_vacancy_folio(
                            new.tenant_id, extract(year from new.created_at)::int);
                    end if;

                    return new;
                end
                $$;

                create trigger vacancy_folio
                before insert on vacancy
                for each row execute function assign_vacancy_folio();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger if exists vacancy_folio on vacancy;
                drop function if exists assign_vacancy_folio();
                drop function if exists next_vacancy_folio(uuid, integer);
                delete from request_folio_counter where kind = 'vacancy';
                """);

            migrationBuilder.DropIndex(
                name: "IX_vacancy_tenant_id_folio",
                table: "vacancy");

            migrationBuilder.DropColumn(
                name: "folio",
                table: "vacancy");
        }
    }
}
