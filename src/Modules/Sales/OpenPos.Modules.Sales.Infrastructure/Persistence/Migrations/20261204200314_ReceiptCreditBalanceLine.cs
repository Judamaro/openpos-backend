// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptCreditBalanceLine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // CLI-04 RN-7: the receipt prints "Saldo pendiente" after a STORE_CREDIT sale. The default templates are seeded at migration time from the
            // current code, so a fresh database already has the line (body contains has_credit_balance: untouched). A template of an earlier install is
            // updated only while it still has the seeded change block and no credit line (the same check as the sibling migrations): an edited body that lost the block is left alone.
            AddSeededCreditBalanceLine(migrationBuilder, "0193a000-0000-7000-8000-000000000a80");
            AddSeededCreditBalanceLine(migrationBuilder, "0193a000-0000-7000-8000-000000000a58");
        }

        private static void AddSeededCreditBalanceLine(MigrationBuilder migrationBuilder, string templateId) =>
            migrationBuilder.Sql(SeededCreditBalanceLineSql(templateId));

        /// <summary>The statement that adds the line to one template; public so the tests can run it against edited and unedited bodies.</summary>
        /// <param name="templateId">The id of the seeded template.</param>
        /// <returns>The SQL.</returns>
        public static string SeededCreditBalanceLineSql(string templateId)
        {
            const string change = "{{#has_change}}\n{{#cols}}Cambio|{{change_total}}{{/cols}}\n{{/has_change}}\n";
            const string credit = "{{#has_credit_balance}}\n{{#cols}}Saldo pendiente|{{credit_balance}}{{/cols}}\n{{/has_credit_balance}}\n";
            return
                $"UPDATE sales.print_templates SET body = replace(body, $old${change}$old$, $new${change}{credit}$new$), version = version + 1, updated_at = now() " +
                $"WHERE id = '{templateId}' AND position($old${change}$old$ IN body) > 0 AND position('has_credit_balance' IN body) = 0;";
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
