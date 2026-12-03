// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StandardAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "sales",
                table: "void_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "sales",
                table: "void_reasons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "sales",
                table: "void_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "sales",
                table: "void_reasons",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "sales",
                table: "sale_lines",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "sales",
                table: "sale_line_taxes",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "sales",
                table: "sale_line_taxes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "sales",
                table: "sale_line_taxes",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "sales",
                table: "sale_line_taxes",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "sales",
                table: "discount_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "sales",
                table: "discount_reasons",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "sales",
                table: "discount_reasons",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "sales",
                table: "discount_reasons",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.Sql(
                """
                UPDATE sales.sale_line_taxes tax SET created_at = sale.created_at, updated_at = sale.created_at
                FROM sales.sale_lines line JOIN sales.sales sale ON sale.id = line.sale_id
                WHERE line.id = tax.sale_line_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "sales",
                table: "void_reasons");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "sales",
                table: "void_reasons");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "sales",
                table: "void_reasons");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "sales",
                table: "void_reasons");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "sales",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "sales",
                table: "sale_line_taxes");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "sales",
                table: "sale_line_taxes");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "sales",
                table: "sale_line_taxes");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "sales",
                table: "sale_line_taxes");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "sales",
                table: "discount_reasons");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "sales",
                table: "discount_reasons");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "sales",
                table: "discount_reasons");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "sales",
                table: "discount_reasons");
        }
    }
}
