// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackupSettingsVersionAndAuditPartitionReads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "platform",
                table: "backup_settings",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // The restricted application role reads the audit partitions directly (archiving, verification): it never gets more than SELECT.
            migrationBuilder.Sql(AuditLogSql.GrantPartitionReads);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "version",
                schema: "platform",
                table: "backup_settings");
        }
    }
}
