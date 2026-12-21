// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CashSessionHolder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "holder_id",
                schema: "cash",
                table: "cash_sessions",
                type: "uuid",
                nullable: true);

            // Until now the opener was the only one who could sell in a session: it holds every existing one.
            migrationBuilder.Sql("UPDATE cash.cash_sessions SET holder_id = opened_by;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "holder_id",
                schema: "cash",
                table: "cash_sessions");
        }
    }
}
