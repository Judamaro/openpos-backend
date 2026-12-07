// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParkAndSplit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sales_last_activity_at",
                schema: "sales",
                table: "sales");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "parked_at",
                schema: "sales",
                table: "sales",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "parked_by",
                schema: "sales",
                table: "sales",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "parked_label",
                schema: "sales",
                table: "sales",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "split_from_id",
                schema: "sales",
                table: "sales",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid[]>(
                name: "split_into",
                schema: "sales",
                table: "sales",
                type: "uuid[]",
                nullable: false,
                defaultValue: new Guid[0]);

            migrationBuilder.CreateIndex(
                name: "ix_sales_last_activity_at",
                schema: "sales",
                table: "sales",
                column: "last_activity_at",
                filter: "status IN ('DRAFT', 'PARKED')");

            migrationBuilder.CreateIndex(
                name: "ix_sales_register_id",
                schema: "sales",
                table: "sales",
                column: "register_id",
                filter: "status = 'PARKED'");

            migrationBuilder.CreateIndex(
                name: "ix_sales_split_from_id",
                schema: "sales",
                table: "sales",
                column: "split_from_id",
                filter: "split_from_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sales_last_activity_at",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_register_id",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_split_from_id",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "parked_at",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "parked_by",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "parked_label",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "split_from_id",
                schema: "sales",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "split_into",
                schema: "sales",
                table: "sales");

            migrationBuilder.CreateIndex(
                name: "ix_sales_last_activity_at",
                schema: "sales",
                table: "sales",
                column: "last_activity_at",
                filter: "status = 'DRAFT'");
        }
    }
}
