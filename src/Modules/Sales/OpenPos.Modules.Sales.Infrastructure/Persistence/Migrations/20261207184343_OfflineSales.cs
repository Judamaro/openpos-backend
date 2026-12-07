// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfflineSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "clock_skew_ms",
                schema: "sales",
                table: "sales",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "late_sync",
                schema: "sales",
                table: "sales",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "provisional_ticket_number",
                schema: "sales",
                table: "sales",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "clock_skew_ms",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "late_sync",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "provisional_ticket_number",
                schema: "sales",
                table: "sales");
        }
    }
}
