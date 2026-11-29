// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sales");

            migrationBuilder.CreateTable(
                name: "discount_reasons",
                schema: "sales",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discount_reasons", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "sales",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cash_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cashier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ticket_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    prices_include_tax_snapshot = table.Column<bool>(type: "boolean", nullable: false),
                    currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    minor_units = table.Column<int>(type: "integer", nullable: false),
                    rounding_mode_snapshot = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    discount_total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    rounding_adjustment = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    paid_total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    change_total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    offline_origin = table.Column<bool>(type: "boolean", nullable: false),
                    client_created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    voided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    void_reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    void_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    voided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    authorized_by = table.Column<Guid>(type: "uuid", nullable: true),
                    engine_version = table.Column<int>(type: "integer", nullable: false),
                    print_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reprint_count = table.Column<int>(type: "integer", nullable: false),
                    pre_bill_printed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    doc_discount_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    doc_discount_value = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    doc_discount_reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    doc_discount_authorized_by = table.Column<Guid>(type: "uuid", nullable: true),
                    doc_discount_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sales", x => x.id);
                    table.CheckConstraint("ck_sales_status", "status IN ('DRAFT','PARKED','SPLIT','PARTIALLY_PAID','COMPLETED','DISCARDED','VOIDED','VOID_PENDING_FISCAL')");
                    table.CheckConstraint("ck_sales_totals", "total >= 0 AND subtotal >= 0 AND tax_total >= 0 AND discount_total >= 0");
                });

            migrationBuilder.CreateTable(
                name: "sale_lines",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku_snapshot = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_snapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sell_by = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    uom = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    no_discount = table.Column<bool>(type: "boolean", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    unit_price_overridden = table.Column<bool>(type: "boolean", nullable: false),
                    unit_cost_snapshot = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    discount_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    discount_value = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    discount_reason_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    discount_authorized_by = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    gross_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    document_discount_share = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    tax_profile_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sale_lines", x => x.id);
                    table.CheckConstraint("ck_sale_lines_amounts", "unit_price >= 0 AND total >= 0 AND net_amount >= 0 AND tax_amount >= 0");
                    table.CheckConstraint("ck_sale_lines_quantity", "quantity > 0 AND quantity <= 99999");
                    table.ForeignKey(
                        name: "fk_sale_lines_sales_sale_id",
                        column: x => x.sale_id,
                        principalSchema: "sales",
                        principalTable: "sales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sale_line_taxes",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tax_rate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(19,6)", nullable: false),
                    is_compound = table.Column<bool>(type: "boolean", nullable: false),
                    fiscal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    @base = table.Column<decimal>(name: "base", type: "numeric(19,4)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sale_line_taxes", x => x.id);
                    table.ForeignKey(
                        name: "fk_sale_line_taxes_sale_lines_sale_line_id",
                        column: x => x.sale_line_id,
                        principalSchema: "sales",
                        principalTable: "sale_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sale_line_taxes_sale_line_id",
                schema: "sales",
                table: "sale_line_taxes",
                column: "sale_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_sale_lines_sale_id_line_no",
                schema: "sales",
                table: "sale_lines",
                columns: new[] { "sale_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sale_lines_variant_id",
                schema: "sales",
                table: "sale_lines",
                column: "variant_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_branch_id_completed_at",
                schema: "sales",
                table: "sales",
                columns: new[] { "branch_id", "completed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sales_cash_session_id_status",
                schema: "sales",
                table: "sales",
                columns: new[] { "cash_session_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_sales_customer_id_completed_at",
                schema: "sales",
                table: "sales",
                columns: new[] { "customer_id", "completed_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_sales_last_activity_at",
                schema: "sales",
                table: "sales",
                column: "last_activity_at",
                filter: "status = 'DRAFT'");

            migrationBuilder.CreateIndex(
                name: "ix_sales_register_id_ticket_number",
                schema: "sales",
                table: "sales",
                columns: new[] { "register_id", "ticket_number" },
                unique: true,
                filter: "ticket_number IS NOT NULL");

            // Reference data: the discount reasons of POS-03 RN-5.
            migrationBuilder.Sql(OpenPos.Modules.Sales.Infrastructure.Persistence.SalesSeed.DiscountReasonsSql);

            // The restricted application role (created by the platform migration) needs DML on this schema; tables added by later
            // migrations of this module inherit the privileges through the default privileges. Sales are documents: they are never
            // deleted once completed, but DRAFTs without lines are (purge job), so DELETE stays granted.
            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA sales TO openpos_app;
                GRANT SELECT ON sales.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA sales TO openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA sales GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "discount_reasons",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "sale_line_taxes",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "sale_lines",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "sales",
                schema: "sales");
        }
    }
}
