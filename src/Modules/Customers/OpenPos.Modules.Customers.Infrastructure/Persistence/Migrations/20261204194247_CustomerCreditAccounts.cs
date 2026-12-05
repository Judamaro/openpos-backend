// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerCreditAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "credit_enabled",
                schema: "customers",
                table: "customers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "credit_limit",
                schema: "customers",
                table: "customers",
                type: "numeric(19,4)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "customer_credit_entries",
                schema: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_method_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cash_session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_credit_entries", x => x.id);
                    table.CheckConstraint("ck_customer_credit_entries_amount", "amount <> 0 AND (type = 'ADJUSTMENT' OR amount > 0)");
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_customers_credit_limit",
                schema: "customers",
                table: "customers",
                sql: "credit_limit >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_customer_credit_entries_customer_id",
                schema: "customers",
                table: "customer_credit_entries",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_credit_entries_sale_id_type",
                schema: "customers",
                table: "customer_credit_entries",
                columns: new[] { "sale_id", "type" },
                unique: true,
                filter: "sale_id IS NOT NULL");

            // The credit ledger is append-only: the application role reads and inserts it but never updates or deletes it.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE ON customers.customer_credit_entries FROM openpos_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_credit_entries",
                schema: "customers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customers_credit_limit",
                schema: "customers",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "credit_enabled",
                schema: "customers",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "credit_limit",
                schema: "customers",
                table: "customers");
        }
    }
}
