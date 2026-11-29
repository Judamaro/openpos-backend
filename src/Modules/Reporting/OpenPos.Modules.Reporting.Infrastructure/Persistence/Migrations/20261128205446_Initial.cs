// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reporting");

            migrationBuilder.CreateTable(
                name: "export_jobs",
                schema: "reporting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    report = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    @params = table.Column<string>(name: "params", type: "jsonb", nullable: false),
                    format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    delimiter = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    page_size = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    row_count = table.Column<int>(type: "integer", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_export_jobs", x => x.id);
                    table.CheckConstraint("ck_export_jobs_status", "status IN ('PENDING','PROCESSING','COMPLETED','FAILED','EXPIRED')");
                });

            migrationBuilder.CreateTable(
                name: "payments_daily_facts",
                schema: "reporting",
                columns: table => new
                {
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cashier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    payment_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments_daily_facts", x => new { x.date, x.branch_id, x.register_id, x.cashier_id, x.method_id });
                });

            migrationBuilder.CreateTable(
                name: "payments_void_facts",
                schema: "reporting",
                columns: table => new
                {
                    sale_date = table.Column<DateOnly>(type: "date", nullable: false),
                    void_date = table.Column<DateOnly>(type: "date", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cashier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    payment_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments_void_facts", x => new { x.sale_date, x.void_date, x.branch_id, x.register_id, x.cashier_id, x.method_id });
                });

            migrationBuilder.CreateTable(
                name: "sales_daily_facts",
                schema: "reporting",
                columns: table => new
                {
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cashier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    units = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    gross = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    net = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    tax = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    sales_count = table.Column<int>(type: "integer", nullable: false),
                    category_sales_count = table.Column<int>(type: "integer", nullable: false),
                    variant_sales_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sales_daily_facts", x => new { x.date, x.branch_id, x.register_id, x.cashier_id, x.variant_id });
                });

            migrationBuilder.CreateTable(
                name: "sales_void_facts",
                schema: "reporting",
                columns: table => new
                {
                    sale_date = table.Column<DateOnly>(type: "date", nullable: false),
                    void_date = table.Column<DateOnly>(type: "date", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cashier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    units = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    gross = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    net = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    tax = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    sales_count = table.Column<int>(type: "integer", nullable: false),
                    category_sales_count = table.Column<int>(type: "integer", nullable: false),
                    variant_sales_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sales_void_facts", x => new { x.sale_date, x.void_date, x.branch_id, x.register_id, x.cashier_id, x.variant_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_export_jobs_expires_at",
                schema: "reporting",
                table: "export_jobs",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_export_jobs_status_created_at",
                schema: "reporting",
                table: "export_jobs",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_payments_daily_facts_branch_id_date",
                schema: "reporting",
                table: "payments_daily_facts",
                columns: new[] { "branch_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_payments_void_facts_void_date",
                schema: "reporting",
                table: "payments_void_facts",
                column: "void_date");

            migrationBuilder.CreateIndex(
                name: "ix_sales_daily_facts_branch_id_date",
                schema: "reporting",
                table: "sales_daily_facts",
                columns: new[] { "branch_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_sales_void_facts_void_date",
                schema: "reporting",
                table: "sales_void_facts",
                column: "void_date");

            // The restricted application role (created by the platform migration) needs DML on this schema; later tables inherit it.
            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA reporting TO openpos_app;
                GRANT SELECT ON reporting.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA reporting TO openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA reporting GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "export_jobs",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "payments_daily_facts",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "payments_void_facts",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "sales_daily_facts",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "sales_void_facts",
                schema: "reporting");
        }
    }
}
