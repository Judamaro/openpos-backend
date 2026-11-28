// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VariantDailySales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "variant_daily_sales",
                schema: "catalog",
                columns: table => new
                {
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    units = table.Column<decimal>(type: "numeric(19,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_variant_daily_sales", x => new { x.variant_id, x.day });
                });

            migrationBuilder.CreateIndex(
                name: "ix_variant_daily_sales_day",
                schema: "catalog",
                table: "variant_daily_sales",
                column: "day");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "variant_daily_sales",
                schema: "catalog");
        }
    }
}
