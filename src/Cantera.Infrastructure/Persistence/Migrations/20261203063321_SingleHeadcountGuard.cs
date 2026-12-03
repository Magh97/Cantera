using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SingleHeadcountGuard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                -- ORG-11. The count in the use case answers nicely and races: two assignees arriving
                -- together both read zero holders. Locking the chair serializes them, so the second
                -- one counts the first and is refused.
                create function employee_single_headcount_guard() returns trigger
                language plpgsql as $$
                declare
                  single boolean;
                  holders integer;
                begin
                  if new.status <> 'active' then
                    return new;
                  end if;

                  select p.single_headcount into single
                    from position p
                   where p.id = new.position_id
                     for update;

                  if single is not true then
                    return new;
                  end if;

                  select count(*) into holders
                    from employee e
                   where e.tenant_id = new.tenant_id
                     and e.position_id = new.position_id
                     and e.status = 'active'
                     and e.id <> new.id;

                  if holders > 0 then
                    raise exception 'The position already has an active holder; it is a single-headcount chair.'
                      using errcode = 'check_violation',
                            constraint = 'employee_single_headcount';
                  end if;

                  return new;
                end
                $$;

                create trigger employee_single_headcount
                  before insert or update of position_id, status on employee
                  for each row execute function employee_single_headcount_guard();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger if exists employee_single_headcount on employee;
                drop function if exists employee_single_headcount_guard();
                """);
        }
    }
}
