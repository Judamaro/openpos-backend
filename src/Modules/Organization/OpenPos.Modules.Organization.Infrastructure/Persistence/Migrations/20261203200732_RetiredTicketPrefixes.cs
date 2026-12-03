// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RetiredTicketPrefixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "retired_ticket_prefixes",
                schema: "organization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_retired_ticket_prefixes", x => x.id);
                    table.ForeignKey(
                        name: "fk_retired_ticket_prefixes_registers_register_id",
                        column: x => x.register_id,
                        principalSchema: "organization",
                        principalTable: "registers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_retired_ticket_prefixes_prefix",
                schema: "organization",
                table: "retired_ticket_prefixes",
                column: "prefix",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_retired_ticket_prefixes_register_id",
                schema: "organization",
                table: "retired_ticket_prefixes",
                column: "register_id");

            // EF Core cannot model expression indexes: the unique index is made case-insensitive by hand (same name as the model's).
            migrationBuilder.Sql("DROP INDEX organization.ix_retired_ticket_prefixes_prefix;");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_retired_ticket_prefixes_prefix ON organization.retired_ticket_prefixes (lower(prefix));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "retired_ticket_prefixes",
                schema: "organization");
        }
    }
}
