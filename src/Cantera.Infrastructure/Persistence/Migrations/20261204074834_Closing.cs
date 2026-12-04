using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cantera.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Closing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "offer_letter_template",
                table: "tenant_setting",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "contract",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_hash = table.Column<string>(type: "text", nullable: false),
                    signature_date = table.Column<DateOnly>(type: "date", nullable: false),
                    signer_name = table.Column<string>(type: "text", nullable: false),
                    contract_type = table.Column<string>(type: "text", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    registered_by = table.Column<Guid>(type: "uuid", nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contract", x => x.id);
                    table.CheckConstraint("contract_dates_check", "start_date >= signature_date");
                    table.CheckConstraint("contract_type_check", "contract_type in ('permanent','temporary','internship','other')");
                    table.ForeignKey(
                        name: "FK_contract_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_contract_stored_file_file_id",
                        column: x => x.file_id,
                        principalTable: "stored_file",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_contract_user_account_registered_by",
                        column: x => x.registered_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "hiring_document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    uploaded_by = table.Column<Guid>(type: "uuid", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hiring_document", x => x.id);
                    table.ForeignKey(
                        name: "FK_hiring_document_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_hiring_document_document_type_document_type_id",
                        column: x => x.document_type_id,
                        principalTable: "document_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hiring_document_stored_file_file_id",
                        column: x => x.file_id,
                        principalTable: "stored_file",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hiring_document_user_account_uploaded_by",
                        column: x => x.uploaded_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "offer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    salary_monthly = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    contract_type = table.Column<string>(type: "text", nullable: false),
                    benefits = table.Column<string>(type: "text", nullable: true),
                    band_override_reason = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false, defaultValue: "draft"),
                    expires_on = table.Column<DateOnly>(type: "date", nullable: true),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    response_evidence = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_offer", x => x.id);
                    table.CheckConstraint("offer_contract_type_check", "contract_type in ('permanent','temporary','internship','other')");
                    table.CheckConstraint("offer_salary_check", "salary_monthly > 0");
                    table.CheckConstraint("offer_status_check", "status in ('draft','extended','accepted','declined','expired')");
                    table.ForeignKey(
                        name: "FK_offer_application_application_id",
                        column: x => x.application_id,
                        principalTable: "application",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_offer_user_account_created_by",
                        column: x => x.created_by,
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "contract_application",
                table: "contract",
                column: "application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contract_file_id",
                table: "contract",
                column: "file_id");

            migrationBuilder.CreateIndex(
                name: "IX_contract_registered_by",
                table: "contract",
                column: "registered_by");

            migrationBuilder.CreateIndex(
                name: "hiring_document_version",
                table: "hiring_document",
                columns: new[] { "application_id", "document_type_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_hiring_document_document_type_id",
                table: "hiring_document",
                column: "document_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_hiring_document_file_id",
                table: "hiring_document",
                column: "file_id");

            migrationBuilder.CreateIndex(
                name: "IX_hiring_document_uploaded_by",
                table: "hiring_document",
                column: "uploaded_by");

            migrationBuilder.CreateIndex(
                name: "IX_offer_created_by",
                table: "offer",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "offer_application",
                table: "offer",
                column: "application_id",
                unique: true);

            migrationBuilder.Sql("""
                alter table offer enable row level security;
                alter table offer force row level security;
                create policy tenant_isolation on offer
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table contract enable row level security;
                alter table contract force row level security;
                create policy tenant_isolation on contract
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                alter table hiring_document enable row level security;
                alter table hiring_document force row level security;
                create policy tenant_isolation on hiring_document
                  using (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                  with check (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contract");

            migrationBuilder.DropTable(
                name: "hiring_document");

            migrationBuilder.DropTable(
                name: "offer");

            migrationBuilder.DropColumn(
                name: "offer_letter_template",
                table: "tenant_setting");
        }
    }
}
