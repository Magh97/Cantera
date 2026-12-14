using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SearchTrigrams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The search compares unaccented text, and an expression index needs an IMMUTABLE
            // function; the extension's unaccent is STABLE. The wrapper is strict and parallel safe,
            // so the planner can use the GIN trigram indexes below for ILIKE '%term%'.
            migrationBuilder.Sql("""
                CREATE EXTENSION IF NOT EXISTS pg_trgm;

                CREATE OR REPLACE FUNCTION cantera_unaccent(text)
                RETURNS text
                LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
                AS $$ SELECT public.unaccent('public.unaccent'::regdictionary, $1) $$;

                CREATE INDEX candidate_full_name_trgm
                    ON candidate USING gin (cantera_unaccent(full_name) gin_trgm_ops)
                    WHERE anonymized_at IS NULL;

                CREATE INDEX candidate_email_trgm
                    ON candidate USING gin (cantera_unaccent(email) gin_trgm_ops)
                    WHERE anonymized_at IS NULL;

                CREATE INDEX employee_full_name_trgm
                    ON employee USING gin (cantera_unaccent(full_name) gin_trgm_ops)
                    WHERE status = 'active';

                CREATE INDEX employee_work_email_trgm
                    ON employee USING gin (cantera_unaccent(work_email) gin_trgm_ops)
                    WHERE status = 'active';

                CREATE INDEX employee_number_trgm
                    ON employee USING gin (employee_number gin_trgm_ops)
                    WHERE status = 'active';

                CREATE INDEX position_title_trgm
                    ON position USING gin (cantera_unaccent(title) gin_trgm_ops);

                CREATE INDEX org_unit_name_trgm
                    ON org_unit USING gin (cantera_unaccent(name) gin_trgm_ops);

                CREATE INDEX vacancy_folio_trgm
                    ON vacancy USING gin (cantera_unaccent(folio) gin_trgm_ops);

                CREATE INDEX headcount_request_folio_trgm
                    ON headcount_request USING gin (cantera_unaccent(folio) gin_trgm_ops);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The extensions stay: unaccent is used by the search and pg_trgm is harmless without
            // these indexes, and another object may depend on them.
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS headcount_request_folio_trgm;
                DROP INDEX IF EXISTS vacancy_folio_trgm;
                DROP INDEX IF EXISTS org_unit_name_trgm;
                DROP INDEX IF EXISTS position_title_trgm;
                DROP INDEX IF EXISTS employee_number_trgm;
                DROP INDEX IF EXISTS employee_work_email_trgm;
                DROP INDEX IF EXISTS employee_full_name_trgm;
                DROP INDEX IF EXISTS candidate_email_trgm;
                DROP INDEX IF EXISTS candidate_full_name_trgm;

                DROP FUNCTION IF EXISTS cantera_unaccent(text);
                """);
        }
    }
}
