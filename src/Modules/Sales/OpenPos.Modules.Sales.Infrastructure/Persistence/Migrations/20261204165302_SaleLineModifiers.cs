// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SaleLineModifiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_modifier",
                schema: "sales",
                table: "sale_lines",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "modifier_option_id",
                schema: "sales",
                table: "sale_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "parent_line_id",
                schema: "sales",
                table: "sale_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_sale_lines_parent_line_id",
                schema: "sales",
                table: "sale_lines",
                column: "parent_line_id");

            migrationBuilder.AddForeignKey(
                name: "fk_sale_lines_sale_lines_parent_line_id",
                schema: "sales",
                table: "sale_lines",
                column: "parent_line_id",
                principalSchema: "sales",
                principalTable: "sale_lines",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // The receipt templates seeded by PaymentsPrintingVoids print modifier sub-lines under their parent (CAT-05 RN-7). Only the default template that
            // nobody edited (version 1, body as seeded) is replaced; an edited one keeps its body and prints the sub-lines as ordinary lines.
            ReplaceSeededReceiptLines(migrationBuilder, "0193a000-0000-7000-8000-000000000a80", "{{#lines}}\n{{name}}\n{{#cols}}  {{quantity}} x {{unit_price}}|{{total}}{{/cols}}\n{{#has_discount}}\n{{#cols}}  Descuento|-{{discount}}{{/cols}}\n{{/has_discount}}\n{{/lines}}\n", "{{#lines}}\n{{#is_modifier}}\n{{#has_amount}}\n{{#cols}}  + {{name}}|{{total}}{{/cols}}\n{{/has_amount}}\n{{^has_amount}}\n  + {{name}}\n{{/has_amount}}\n{{/is_modifier}}\n{{^is_modifier}}\n{{name}}\n{{#cols}}  {{quantity}} x {{unit_price}}|{{total}}{{/cols}}\n{{#has_discount}}\n{{#cols}}  Descuento|-{{discount}}{{/cols}}\n{{/has_discount}}\n{{/is_modifier}}\n{{/lines}}\n");
            ReplaceSeededReceiptLines(migrationBuilder, "0193a000-0000-7000-8000-000000000a58", "{{#lines}}\n{{name}}\n{{#cols}}{{quantity}} x {{unit_price}}|{{total}}{{/cols}}\n{{#has_discount}}\n{{#cols}}Desc.|-{{discount}}{{/cols}}\n{{/has_discount}}\n{{/lines}}\n", "{{#lines}}\n{{#is_modifier}}\n{{#has_amount}}\n{{#cols}}  + {{name}}|{{total}}{{/cols}}\n{{/has_amount}}\n{{^has_amount}}\n  + {{name}}\n{{/has_amount}}\n{{/is_modifier}}\n{{^is_modifier}}\n{{name}}\n{{#cols}}{{quantity}} x {{unit_price}}|{{total}}{{/cols}}\n{{#has_discount}}\n{{#cols}}Desc.|-{{discount}}{{/cols}}\n{{/has_discount}}\n{{/is_modifier}}\n{{/lines}}\n");
        }

        private static void ReplaceSeededReceiptLines(MigrationBuilder migrationBuilder, string templateId, string oldLines, string newLines) =>
            migrationBuilder.Sql(
                $"UPDATE sales.print_templates SET body = replace(body, $old${oldLines}$old$, $new${newLines}$new$), version = version + 1, updated_at = now() " +
                $"WHERE id = '{templateId}' AND version = 1 AND position($old${oldLines}$old$ IN body) > 0;");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_sale_lines_sale_lines_parent_line_id",
                schema: "sales",
                table: "sale_lines");

            migrationBuilder.DropIndex(
                name: "ix_sale_lines_parent_line_id",
                schema: "sales",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "is_modifier",
                schema: "sales",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "modifier_option_id",
                schema: "sales",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "parent_line_id",
                schema: "sales",
                table: "sale_lines");
        }
    }
}
