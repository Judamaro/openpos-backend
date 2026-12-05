// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LedgerSequence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // seq orders the ledger of a customer (UUIDv7 ids are not monotonic within a millisecond). The lines that already exist get it in id order,
            // then the column becomes an identity that continues after them; new lines are inserted under the row lock of the customer, so identity order is ledger order.
            foreach (var table in new[] { "customer_loyalty_entries", "customer_credit_entries" })
            {
                migrationBuilder.Sql($"ALTER TABLE customers.{table} ADD COLUMN seq bigint;");
                migrationBuilder.Sql($"UPDATE customers.{table} e SET seq = o.n FROM (SELECT id, row_number() OVER (ORDER BY id) AS n FROM customers.{table}) o WHERE e.id = o.id;");
                migrationBuilder.Sql($"ALTER TABLE customers.{table} ALTER COLUMN seq SET NOT NULL;");
                migrationBuilder.Sql($"DO $$ BEGIN EXECUTE format('ALTER TABLE customers.{table} ALTER COLUMN seq ADD GENERATED ALWAYS AS IDENTITY (START WITH %s)', (SELECT coalesce(max(seq), 0) + 1 FROM customers.{table})); END $$;");

                // The application role inserts the lines, so it needs the identity sequence.
                migrationBuilder.Sql($"GRANT USAGE, SELECT ON SEQUENCE customers.{table}_seq_seq TO openpos_app;");
            }

            migrationBuilder.CreateIndex(
                name: "ix_customer_loyalty_entries_customer_id_seq",
                schema: "customers",
                table: "customer_loyalty_entries",
                columns: new[] { "customer_id", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_credit_entries_customer_id_seq",
                schema: "customers",
                table: "customer_credit_entries",
                columns: new[] { "customer_id", "seq" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_customer_loyalty_entries_customer_id_seq",
                schema: "customers",
                table: "customer_loyalty_entries");

            migrationBuilder.DropIndex(
                name: "ix_customer_credit_entries_customer_id_seq",
                schema: "customers",
                table: "customer_credit_entries");

            migrationBuilder.DropColumn(
                name: "seq",
                schema: "customers",
                table: "customer_loyalty_entries");

            migrationBuilder.DropColumn(
                name: "seq",
                schema: "customers",
                table: "customer_credit_entries");
        }
    }
}
