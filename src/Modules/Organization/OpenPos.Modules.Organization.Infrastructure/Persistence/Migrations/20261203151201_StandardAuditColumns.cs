// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StandardAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "organization",
                table: "currency_denominations",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "organization",
                table: "currency_denominations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "organization",
                table: "currency_denominations",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "organization",
                table: "currency_denominations",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "organization",
                table: "currencies",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "organization",
                table: "currencies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "organization",
                table: "currencies",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "organization",
                table: "currencies",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "organization",
                table: "currency_denominations");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "organization",
                table: "currency_denominations");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "organization",
                table: "currency_denominations");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "organization",
                table: "currency_denominations");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "organization",
                table: "currencies");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "organization",
                table: "currencies");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "organization",
                table: "currencies");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "organization",
                table: "currencies");
        }
    }
}
