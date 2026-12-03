// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StandardAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "inventory",
                table: "stock_levels",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "inventory",
                table: "stock_levels",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "inventory",
                table: "stock_alerts",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "inventory",
                table: "stock_adjustment_lines",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "inventory",
                table: "stock_adjustment_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "inventory",
                table: "stock_adjustment_lines",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "inventory",
                table: "stock_adjustment_lines",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "inventory",
                table: "inventory_settings",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "inventory",
                table: "inventory_settings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "inventory",
                table: "adjustment_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "inventory",
                table: "adjustment_reasons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "inventory",
                table: "adjustment_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "inventory",
                table: "adjustment_reasons",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.Sql(
                """
                UPDATE inventory.stock_adjustment_lines line SET created_at = adjustment.created_at, updated_at = adjustment.created_at
                FROM inventory.stock_adjustments adjustment WHERE adjustment.id = line.adjustment_id;
                UPDATE inventory.stock_levels SET created_at = updated_at;
                UPDATE inventory.inventory_settings SET created_at = updated_at;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "inventory",
                table: "stock_levels");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "inventory",
                table: "stock_levels");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "inventory",
                table: "stock_alerts");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "inventory",
                table: "stock_adjustment_lines");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "inventory",
                table: "stock_adjustment_lines");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "inventory",
                table: "stock_adjustment_lines");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "inventory",
                table: "stock_adjustment_lines");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "inventory",
                table: "inventory_settings");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "inventory",
                table: "inventory_settings");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "inventory",
                table: "adjustment_reasons");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "inventory",
                table: "adjustment_reasons");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "inventory",
                table: "adjustment_reasons");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "inventory",
                table: "adjustment_reasons");
        }
    }
}
