// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackupsAndAuditArchives : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_archives",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partition = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    range_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    range_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    row_count = table.Column<long>(type: "bigint", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    signature = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_archives", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "backup_settings",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    schedule_hour = table.Column<int>(type: "integer", nullable: false),
                    retention_daily = table.Column<int>(type: "integer", nullable: false),
                    retention_weekly = table.Column<int>(type: "integer", nullable: false),
                    retention_monthly = table.Column<int>(type: "integer", nullable: false),
                    destination_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    test_restore_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_backup_settings", x => x.id);
                    table.CheckConstraint("ck_backup_settings_hour", "schedule_hour BETWEEN 0 AND 23");
                    table.CheckConstraint("ck_backup_settings_singleton", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "backups",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    core_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    schema_version = table.Column<string>(type: "jsonb", nullable: true),
                    destinations = table.Column<string>(type: "jsonb", nullable: true),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_backups", x => x.id);
                    table.CheckConstraint("ck_backups_status", "status IN ('RUNNING','COMPLETED','FAILED','PRUNED')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_archives_partition",
                schema: "platform",
                table: "audit_archives",
                column: "partition",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_audit_archives_range_from",
                schema: "platform",
                table: "audit_archives",
                column: "range_from");

            migrationBuilder.CreateIndex(
                name: "ix_backups_started_at_id",
                schema: "platform",
                table: "backups",
                columns: new[] { "started_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_backups_status_finished_at",
                schema: "platform",
                table: "backups",
                columns: new[] { "status", "finished_at" });
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON platform.backups, platform.backup_settings, platform.audit_archives TO openpos_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_archives",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "backup_settings",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "backups",
                schema: "platform");
        }
    }
}
