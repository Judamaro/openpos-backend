// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoyaltyAndCoupons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "doc_discount_coupon_code",
                schema: "sales",
                table: "sales",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "doc_discount_coupon_id",
                schema: "sales",
                table: "sales",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "doc_discount_points",
                schema: "sales",
                table: "sales",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "doc_discount_source",
                schema: "sales",
                table: "sales",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "MANUAL");

            migrationBuilder.CreateTable(
                name: "coupons",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    value = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    min_purchase = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    max_uses = table.Column<int>(type: "integer", nullable: true),
                    max_uses_per_customer = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_coupons", x => x.id);
                    table.CheckConstraint("ck_coupons_limits", "(min_purchase IS NULL OR min_purchase >= 0) AND (max_uses IS NULL OR max_uses >= 1) AND (max_uses_per_customer IS NULL OR max_uses_per_customer >= 1)");
                    table.CheckConstraint("ck_coupons_status", "status IN ('ACTIVE', 'ARCHIVED')");
                    table.CheckConstraint("ck_coupons_type", "type IN ('PERCENT', 'AMOUNT')");
                    table.CheckConstraint("ck_coupons_validity", "valid_to IS NULL OR valid_to > valid_from");
                    table.CheckConstraint("ck_coupons_value", "value > 0 AND (type = 'AMOUNT' OR value <= 100)");
                });

            migrationBuilder.CreateTable(
                name: "coupon_redemptions",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    coupon_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    redeemed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_coupon_redemptions", x => x.id);
                    table.ForeignKey(
                        name: "fk_coupon_redemptions_coupons_coupon_id",
                        column: x => x.coupon_id,
                        principalSchema: "sales",
                        principalTable: "coupons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_coupon_redemptions_sales_sale_id",
                        column: x => x.sale_id,
                        principalSchema: "sales",
                        principalTable: "sales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_sales_doc_discount_source",
                schema: "sales",
                table: "sales",
                sql: "doc_discount_source IN ('MANUAL', 'LOYALTY', 'COUPON')");

            migrationBuilder.CreateIndex(
                name: "ix_coupon_redemptions_coupon_id_customer_id",
                schema: "sales",
                table: "coupon_redemptions",
                columns: new[] { "coupon_id", "customer_id" },
                filter: "released_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_coupon_redemptions_sale_id",
                schema: "sales",
                table: "coupon_redemptions",
                column: "sale_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_coupons_code",
                schema: "sales",
                table: "coupons",
                column: "code",
                unique: true);

            // CLI-03 RN-8: the receipt shows the points earned and the balance. The default templates are seeded at migration time from the current code, so a
            // fresh database already has the block (body contains has_loyalty: untouched). A template of an earlier install gets the block after the layaway
            // block, keeping whatever the user edited around it.
            AddSeededLoyaltyBlock(migrationBuilder, "0193a000-0000-7000-8000-000000000a80");
            AddSeededLoyaltyBlock(migrationBuilder, "0193a000-0000-7000-8000-000000000a58");
        }

        private static void AddSeededLoyaltyBlock(MigrationBuilder migrationBuilder, string templateId) =>
            migrationBuilder.Sql(SeededLoyaltyBlockSql(templateId));

        /// <summary>The statement that adds the loyalty block to one template; public so the tests can run it against edited and unedited bodies.</summary>
        /// <param name="templateId">The id of the seeded template.</param>
        /// <returns>The SQL.</returns>
        public static string SeededLoyaltyBlockSql(string templateId)
        {
            const string layaway = "{{#cols}}Vence|{{layaway_expires}}{{/cols}}\n{{/has_layaway}}\n";
            const string loyalty = "{{#has_loyalty}}\n{{#cols}}Puntos ganados|{{loyalty_earned}}{{/cols}}\n{{#cols}}Saldo de puntos|{{loyalty_balance}}{{/cols}}\n{{/has_loyalty}}\n";
            return
                $"UPDATE sales.print_templates SET body = replace(body, $old${layaway}$old$, $new${layaway}{loyalty}$new$), version = version + 1, updated_at = now() " +
                $"WHERE id = '{templateId}' AND position($old${layaway}$old$ IN body) > 0 AND position('has_loyalty' IN body) = 0;";
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "coupon_redemptions",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "coupons",
                schema: "sales");

            migrationBuilder.DropCheckConstraint(
                name: "ck_sales_doc_discount_source",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "doc_discount_coupon_code",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "doc_discount_coupon_id",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "doc_discount_points",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "doc_discount_source",
                schema: "sales",
                table: "sales");
        }
    }
}
