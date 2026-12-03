// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StandardAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "cash",
                table: "cash_movement_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "cash",
                table: "cash_movement_reasons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "cash",
                table: "cash_movement_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "cash",
                table: "cash_movement_reasons",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "cash",
                table: "cash_movement_reasons");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "cash",
                table: "cash_movement_reasons");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "cash",
                table: "cash_movement_reasons");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "cash",
                table: "cash_movement_reasons");
        }
    }
}
