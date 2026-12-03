// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentCardBrandLast4 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "card_brand",
                schema: "sales",
                table: "payments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last4",
                schema: "sales",
                table: "payments",
                type: "character(4)",
                fixedLength: true,
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_last4",
                schema: "sales",
                table: "payments",
                sql: "last4 ~ '^[0-9]{4}$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_last4",
                schema: "sales",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "card_brand",
                schema: "sales",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "last4",
                schema: "sales",
                table: "payments");
        }
    }
}
