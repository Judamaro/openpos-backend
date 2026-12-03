// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StandardAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "catalog",
                table: "variant_barcodes",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "catalog",
                table: "tax_profile_rates",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "catalog",
                table: "tax_profile_rates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "catalog",
                table: "tax_profile_rates",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "catalog",
                table: "tax_profile_rates",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.Sql(
                """
                UPDATE catalog.tax_profile_rates link SET created_at = profile.created_at, updated_at = profile.created_at
                FROM catalog.tax_profiles profile WHERE profile.id = link.profile_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "version",
                schema: "catalog",
                table: "variant_barcodes");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "catalog",
                table: "tax_profile_rates");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "catalog",
                table: "tax_profile_rates");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "catalog",
                table: "tax_profile_rates");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "catalog",
                table: "tax_profile_rates");
        }
    }
}
