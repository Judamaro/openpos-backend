// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LateSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "difference_before_late_sync",
                schema: "cash",
                table: "cash_sessions",
                type: "numeric(19,4)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "late_sync",
                schema: "cash",
                table: "cash_movements",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "difference_before_late_sync",
                schema: "cash",
                table: "cash_sessions");

            migrationBuilder.DropColumn(
                name: "late_sync",
                schema: "cash",
                table: "cash_movements");
        }
    }
}
