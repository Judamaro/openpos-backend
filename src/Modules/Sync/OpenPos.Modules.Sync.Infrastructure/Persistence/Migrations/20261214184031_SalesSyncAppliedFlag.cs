// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sync.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SalesSyncAppliedFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "sales_sync_applied_scanned_until",
                schema: "sync",
                table: "sync_settings");

            migrationBuilder.AddColumn<bool>(
                name: "sale_flagged",
                schema: "sync",
                table: "sync_operations",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false");

            migrationBuilder.CreateIndex(
                name: "ix_sync_operations_sale_unflagged",
                schema: "sync",
                table: "sync_operations",
                column: "op_id",
                filter: "type = 'sale.completed_offline' AND status IN ('APPLIED', 'CONFLICT') AND document_id IS NOT NULL AND NOT sale_flagged");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sync_operations_sale_unflagged",
                schema: "sync",
                table: "sync_operations");

            migrationBuilder.DropColumn(
                name: "sale_flagged",
                schema: "sync",
                table: "sync_operations");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sales_sync_applied_scanned_until",
                schema: "sync",
                table: "sync_settings",
                type: "timestamp with time zone",
                nullable: true);
        }
    }
}
