// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentsPrintingVoids : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payments",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cash_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    method_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind_snapshot = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    opens_drawer = table.Column<bool>(type: "boolean", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    tendered_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    change_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    provider_transaction_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    proof_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments", x => x.id);
                    table.CheckConstraint("ck_payments_amounts", "amount > 0 AND change_amount >= 0 AND (tendered_amount IS NULL OR tendered_amount >= amount)");
                    table.CheckConstraint("ck_payments_status", "status IN ('CAPTURED','PENDING','FAILED','REFUNDED')");
                    table.ForeignKey(
                        name: "fk_payments_sales_sale_id",
                        column: x => x.sale_id,
                        principalSchema: "sales",
                        principalTable: "sales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "print_templates",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    paper_width = table.Column<int>(type: "integer", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_print_templates", x => x.id);
                    table.CheckConstraint("ck_print_templates_paper_width", "paper_width IN (58, 80)");
                    table.CheckConstraint("ck_print_templates_type", "type IN ('RECEIPT','Z_REPORT','CASH_MOVEMENT','KITCHEN')");
                });

            migrationBuilder.CreateTable(
                name: "printers",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    connection_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    paper_width = table.Column<int>(type: "integer", nullable: false),
                    codepage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_printers", x => x.id);
                    table.CheckConstraint("ck_printers_paper_width", "paper_width IN (58, 80)");
                    table.CheckConstraint("ck_printers_status", "status IN ('ACTIVE','DISABLED')");
                });

            migrationBuilder.CreateTable(
                name: "void_reasons",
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
                    table.PrimaryKey("pk_void_reasons", x => x.code);
                });

            migrationBuilder.CreateIndex(
                name: "ix_payments_cash_session_id_status",
                schema: "sales",
                table: "payments",
                columns: new[] { "cash_session_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_payments_method_id",
                schema: "sales",
                table: "payments",
                column: "method_id");

            migrationBuilder.CreateIndex(
                name: "ix_payments_sale_id_position",
                schema: "sales",
                table: "payments",
                columns: new[] { "sale_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_print_templates_type_paper_width",
                schema: "sales",
                table: "print_templates",
                columns: new[] { "type", "paper_width" },
                unique: true,
                filter: "is_default AND register_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_print_templates_type_paper_width_register_id",
                schema: "sales",
                table: "print_templates",
                columns: new[] { "type", "paper_width", "register_id" },
                unique: true,
                filter: "is_default AND register_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_printers_branch_id",
                schema: "sales",
                table: "printers",
                column: "branch_id");

            // Reference data: the void reasons of POS-06 and the default print templates of TIC-01.
            migrationBuilder.Sql(OpenPos.Modules.Sales.Infrastructure.Persistence.SalesSeed.VoidReasonsSql);
            migrationBuilder.Sql(OpenPos.Modules.Sales.Infrastructure.Persistence.SalesSeed.PrintTemplatesSql);

            // Payments are a financial record: the application role inserts and reads them, and the only thing it may ever change afterwards is the
            // status (CAPTURED to REFUNDED when the sale is voided) and its update stamp. No DELETE, no other column. The default privileges of the
            // schema grant everything to new tables, so they are narrowed here.
            migrationBuilder.Sql(
                """
                REVOKE UPDATE, DELETE ON sales.payments FROM openpos_app;
                GRANT SELECT, INSERT ON sales.payments TO openpos_app;
                GRANT UPDATE (status, updated_at) ON sales.payments TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payments",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "print_templates",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "printers",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "void_reasons",
                schema: "sales");
        }
    }
}
