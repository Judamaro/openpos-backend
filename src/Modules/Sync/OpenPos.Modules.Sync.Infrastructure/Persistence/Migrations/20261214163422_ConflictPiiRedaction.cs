// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sync.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConflictPiiRedaction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "conflict_pii_retention_days",
                schema: "sync",
                table: "sync_settings",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pii_redacted_at",
                schema: "sync",
                table: "sync_conflicts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_sync_settings_conflict_pii_retention_days",
                schema: "sync",
                table: "sync_settings",
                sql: "conflict_pii_retention_days >= 7 AND conflict_pii_retention_days <= 3650");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sync_settings_conflict_pii_retention_days",
                schema: "sync",
                table: "sync_settings");

            migrationBuilder.DropColumn(
                name: "conflict_pii_retention_days",
                schema: "sync",
                table: "sync_settings");

            migrationBuilder.DropColumn(
                name: "pii_redacted_at",
                schema: "sync",
                table: "sync_conflicts");
        }
    }
}
