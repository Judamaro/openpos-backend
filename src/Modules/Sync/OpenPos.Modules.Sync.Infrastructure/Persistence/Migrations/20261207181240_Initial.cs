// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Sync.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sync");

            migrationBuilder.CreateTable(
                name: "sync_settings",
                schema: "sync",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    ticket_block_size = table.Column<int>(type: "integer", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_settings", x => x.id);
                    table.CheckConstraint("ck_sync_settings_single_row", "id = 1");
                    table.CheckConstraint("ck_sync_settings_ticket_block_size", "ticket_block_size >= 10 AND ticket_block_size <= 10000");
                });

            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA sync TO openpos_app;
                GRANT SELECT ON sync.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA sync TO openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA sync GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sync_settings",
                schema: "sync");
        }
    }
}
