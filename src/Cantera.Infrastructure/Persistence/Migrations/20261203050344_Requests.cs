using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Requests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "headcount_request",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    headcount = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    target_start_date = table.Column<DateOnly>(type: "date", nullable: true),
                    justification = table.Column<string>(type: "text", nullable: false),
                    budget_monthly = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    funding_source = table.Column<string>(type: "text", nullable: false),
                    replaces_employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    on_behalf_of_employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false, defaultValue: "draft"),
                    approval_round = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    requester_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_headcount_request", x => x.id);
                    table.CheckConstraint("headcount_request_headcount_check", "headcount between 1 and 50");
                    table.CheckConstraint("headcount_request_kind_check", "kind in ('new','replacement')");
                    table.CheckConstraint("headcount_request_new_names_nobody", "kind <> 'new' or replaces_employee_id is null");
                    table.CheckConstraint("headcount_request_replacement_names_someone", "kind <> 'replacement' or replaces_employee_id is not null");
                    table.CheckConstraint("headcount_request_status_check", "status in ('draft','pending_approval','approved','rejected','cancelled','filled')");
                    table.CheckConstraint("headcount_request_two_employees", "on_behalf_of_employee_id is null or replaces_employee_id is null or on_behalf_of_employee_id <> replaces_employee_id");
                    table.ForeignKey(
                        name: "FK_headcount_request_employee_on_behalf_of_employee_id",
                        column: x => x.on_behalf_of_employee_id,
                        principalTable: "employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_headcount_request_employee_replaces_employee_id",
                        column: x => x.replaces_employee_id,
                        principalTable: "employee",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_headcount_request_job_template_template_id",
                        column: x => x.template_id,
                        principalTable: "job_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_headcount_request_org_unit_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_headcount_request_position_position_id",
                        column: x => x.position_id,
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_headcount_request_user_account_requester_id",
                        column: x => x.requester_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "request_approval",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    round = table.Column<short>(type: "smallint", nullable: false),
                    level = table.Column<short>(type: "smallint", nullable: false),
                    decision = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_at_decision = table.Column<string>(type: "text", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_request_approval", x => x.id);
                    table.CheckConstraint("request_approval_decision_check", "decision in ('approved','rejected')");
                    table.CheckConstraint("request_approval_level_check", "level in (1,2)");
                    table.ForeignKey(
                        name: "FK_request_approval_headcount_request_request_id",
                        column: x => x.request_id,
                        principalTable: "headcount_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_request_approval_user_account_actor_id",
                        column: x => x.actor_id,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "headcount_request_inbox",
                table: "headcount_request",
                columns: new[] { "tenant_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "headcount_request_unit",
                table: "headcount_request",
                columns: new[] { "tenant_id", "unit_id" });

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_on_behalf_of_employee_id",
                table: "headcount_request",
                column: "on_behalf_of_employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_position_id",
                table: "headcount_request",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_replaces_employee_id",
                table: "headcount_request",
                column: "replaces_employee_id");

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_requester_id",
                table: "headcount_request",
                column: "requester_id");

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_template_id",
                table: "headcount_request",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "IX_headcount_request_unit_id",
                table: "headcount_request",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_request_approval_actor_id",
                table: "request_approval",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_request_approval_request_id_round_level",
                table: "request_approval",
                columns: new[] { "request_id", "round", "level" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "request_approval_actor",
                table: "request_approval",
                columns: new[] { "tenant_id", "actor_id" });

            migrationBuilder.Sql("""
                alter table headcount_request enable row level security;
                alter table headcount_request force row level security;
                create policy tenant_isolation on headcount_request
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table request_approval enable row level security;
                alter table request_approval force row level security;
                create policy tenant_isolation on request_approval
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                -- A replacement request names the person who left, and the column check only proves
                -- that somebody was named. That the named person has actually left needs a row from
                -- employee, which a check constraint cannot read, so the rule is a trigger.
                create function headcount_request_replacement_terminated() returns trigger
                language plpgsql as $$
                begin
                  if new.kind = 'replacement' and new.replaces_employee_id is not null then
                    if not exists (
                      select 1
                        from employee
                       where id = new.replaces_employee_id
                         and tenant_id = new.tenant_id
                         and status = 'terminated') then
                      raise exception
                        'A replacement request must name an employee of this tenant who has left; % did not.',
                        new.replaces_employee_id
                        using errcode = 'check_violation',
                              constraint = 'headcount_request_replacement_terminated';
                    end if;
                  end if;
                  return new;
                end
                $$;

                create trigger headcount_request_replacement
                  before insert or update on headcount_request
                  for each row execute function headcount_request_replacement_terminated();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger if exists headcount_request_replacement on headcount_request;
                drop function if exists headcount_request_replacement_terminated();
                """);

            migrationBuilder.DropTable(
                name: "request_approval");

            migrationBuilder.DropTable(
                name: "headcount_request");
        }
    }
}
