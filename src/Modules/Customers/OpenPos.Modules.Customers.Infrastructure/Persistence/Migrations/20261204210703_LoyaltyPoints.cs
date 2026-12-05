// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoyaltyPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_loyalty_entries",
                schema: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    points = table.Column<int>(type: "integer", nullable: false),
                    balance_after = table.Column<int>(type: "integer", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_loyalty_entries", x => x.id);
                    table.CheckConstraint("ck_customer_loyalty_entries_points", "points <> 0 AND (type = 'ADJUSTMENT' OR (type IN ('EARN', 'REFUND') AND points > 0) OR (type IN ('REDEEM', 'REVERSAL') AND points < 0))");
                });

            migrationBuilder.CreateTable(
                name: "loyalty_settings",
                schema: "customers",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    amount_per_point = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    point_value = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    min_points_to_redeem = table.Column<int>(type: "integer", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_loyalty_settings", x => x.id);
                    table.CheckConstraint("ck_loyalty_settings_rules", "amount_per_point > 0 AND point_value > 0 AND min_points_to_redeem >= 0");
                    table.CheckConstraint("ck_loyalty_settings_single_row", "id = 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_loyalty_entries_customer_id",
                schema: "customers",
                table: "customer_loyalty_entries",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_loyalty_entries_sale_id_type",
                schema: "customers",
                table: "customer_loyalty_entries",
                columns: new[] { "sale_id", "type" },
                unique: true,
                filter: "sale_id IS NOT NULL");

            // The loyalty ledger is append-only: the application role reads and inserts it but never updates or deletes it.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE ON customers.customer_loyalty_entries FROM openpos_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_loyalty_entries",
                schema: "customers");

            migrationBuilder.DropTable(
                name: "loyalty_settings",
                schema: "customers");
        }
    }
}
