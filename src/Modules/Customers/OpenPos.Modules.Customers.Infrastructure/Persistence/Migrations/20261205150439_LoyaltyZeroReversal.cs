// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoyaltyZeroReversal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_loyalty_entries_points",
                schema: "customers",
                table: "customer_loyalty_entries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_loyalty_entries_points",
                schema: "customers",
                table: "customer_loyalty_entries",
                sql: "(type = 'ADJUSTMENT' AND points <> 0) OR (type = 'EARN' AND points > 0) OR (type = 'REDEEM' AND points < 0) OR (type = 'REFUND' AND points >= 0) OR (type = 'REVERSAL' AND points <= 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_loyalty_entries_points",
                schema: "customers",
                table: "customer_loyalty_entries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_loyalty_entries_points",
                schema: "customers",
                table: "customer_loyalty_entries",
                sql: "points <> 0 AND (type = 'ADJUSTMENT' OR (type IN ('EARN', 'REFUND') AND points > 0) OR (type IN ('REDEEM', 'REVERSAL') AND points < 0))");
        }
    }
}
