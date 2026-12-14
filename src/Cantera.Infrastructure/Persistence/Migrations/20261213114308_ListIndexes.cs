using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The candidate search orders by name inside the tenant; the roster filters by status.
            // The audit and request lists already have their (tenant, time) and (tenant, status,
            // created_at) indexes from the initial schema.
            migrationBuilder.Sql("""
                create index if not exists candidate_tenant_name on candidate (tenant_id, full_name);
                create index if not exists candidate_tenant_created on candidate (tenant_id, created_at desc);
                create index if not exists employee_tenant_status_name on employee (tenant_id, status, full_name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop index if exists candidate_tenant_name;
                drop index if exists candidate_tenant_created;
                drop index if exists employee_tenant_status_name;
                """);
        }
    }
}
