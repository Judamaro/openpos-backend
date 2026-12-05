// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LayawayPartialPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sales_status",
                schema: "sales",
                table: "sales");

            migrationBuilder.AddColumn<string>(
                name: "cancel_reason",
                schema: "sales",
                table: "sales",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cancelled_at",
                schema: "sales",
                table: "sales",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cancelled_by",
                schema: "sales",
                table: "sales",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "layaway_expires_at",
                schema: "sales",
                table: "sales",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sales_settings",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    layaway_min_deposit_percent = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    layaway_days = table.Column<int>(type: "integer", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sales_settings", x => x.id);
                    table.CheckConstraint("ck_sales_settings_layaway", "layaway_min_deposit_percent >= 0 AND layaway_min_deposit_percent <= 100 AND layaway_days >= 1 AND layaway_days <= 365");
                    table.CheckConstraint("ck_sales_settings_single_row", "id = 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_sales_branch_id_layaway_expires_at",
                schema: "sales",
                table: "sales",
                columns: new[] { "branch_id", "layaway_expires_at" },
                filter: "status = 'PARTIALLY_PAID'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sales_status",
                schema: "sales",
                table: "sales",
                sql: "status IN ('DRAFT','PARKED','SPLIT','PARTIALLY_PAID','COMPLETED','CANCELLED','DISCARDED','VOIDED','VOID_PENDING_FISCAL')");

            // PAG-03 RN-8: the receipt of a layaway shows total, paid, balance and expiry. The default templates are seeded at migration time from the current
            // code, so a fresh database already has the block (body contains has_layaway: untouched). A template of an earlier install gets the block after the
            // credit balance line, keeping whatever the user edited around it.
            AddSeededLayawayBlock(migrationBuilder, "0193a000-0000-7000-8000-000000000a80");
            AddSeededLayawayBlock(migrationBuilder, "0193a000-0000-7000-8000-000000000a58");
        }

        private static void AddSeededLayawayBlock(MigrationBuilder migrationBuilder, string templateId) =>
            migrationBuilder.Sql(SeededLayawayBlockSql(templateId));

        /// <summary>The statement that adds the layaway block to one template; public so the tests can run it against edited and unedited bodies.</summary>
        /// <param name="templateId">The id of the seeded template.</param>
        /// <returns>The SQL.</returns>
        public static string SeededLayawayBlockSql(string templateId)
        {
            const string credit = "{{#has_credit_balance}}\n{{#cols}}Saldo pendiente|{{credit_balance}}{{/cols}}\n{{/has_credit_balance}}\n";
            const string layaway = "{{#has_layaway}}\n{{#center}}{{#bold}}SEPARADO{{/bold}}{{/center}}\n{{#cols}}Total|{{layaway_total}}{{/cols}}\n{{#cols}}Abonado|{{layaway_paid}}{{/cols}}\n{{#bold}}{{#cols}}Saldo|{{layaway_balance}}{{/cols}}{{/bold}}\n{{#cols}}Vence|{{layaway_expires}}{{/cols}}\n{{/has_layaway}}\n";
            return
                $"UPDATE sales.print_templates SET body = replace(body, $old${credit}$old$, $new${credit}{layaway}$new$), version = version + 1, updated_at = now() " +
                $"WHERE id = '{templateId}' AND position($old${credit}$old$ IN body) > 0 AND position('has_layaway' IN body) = 0;";
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old status constraint has no CANCELLED and the old version cannot complete a layaway: refuse while any exist instead of corrupting them.
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM sales.sales WHERE status IN ('PARTIALLY_PAID', 'CANCELLED')) THEN RAISE EXCEPTION 'sales has layaways (PARTIALLY_PAID or CANCELLED): complete or cancel the layaways and remove the cancelled sales before rolling back'; END IF; END $$;");

            migrationBuilder.DropTable(
                name: "sales_settings",
                schema: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_branch_id_layaway_expires_at",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropCheckConstraint(
                name: "ck_sales_status",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "cancel_reason",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "cancelled_at",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "cancelled_by",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "layaway_expires_at",
                schema: "sales",
                table: "sales");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sales_status",
                schema: "sales",
                table: "sales",
                sql: "status IN ('DRAFT','PARKED','SPLIT','PARTIALLY_PAID','COMPLETED','DISCARDED','VOIDED','VOID_PENDING_FISCAL')");
        }
    }
}
