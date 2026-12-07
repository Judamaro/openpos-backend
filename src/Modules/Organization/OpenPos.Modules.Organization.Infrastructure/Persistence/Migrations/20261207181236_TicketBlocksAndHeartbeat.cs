// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TicketBlocksAndHeartbeat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "clock_skew_ms",
                schema: "organization",
                table: "terminals",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "oldest_pending_at",
                schema: "organization",
                table: "terminals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "pending_operations",
                schema: "organization",
                table: "terminals",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ticket_number_blocks",
                schema: "organization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    range_from = table.Column<long>(type: "bigint", nullable: false),
                    range_to = table.Column<long>(type: "bigint", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    exhausted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ticket_number_blocks", x => x.id);
                    table.CheckConstraint("ck_ticket_number_blocks_range", "range_from >= 1 AND range_to >= range_from");
                    table.ForeignKey(
                        name: "fk_ticket_number_blocks_registers_register_id",
                        column: x => x.register_id,
                        principalSchema: "organization",
                        principalTable: "registers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ticket_number_blocks_terminals_terminal_id",
                        column: x => x.terminal_id,
                        principalSchema: "organization",
                        principalTable: "terminals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ticket_number_blocks_register_id_range_from",
                schema: "organization",
                table: "ticket_number_blocks",
                columns: new[] { "register_id", "range_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ticket_number_blocks_terminal_id",
                schema: "organization",
                table: "ticket_number_blocks",
                column: "terminal_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ticket_number_blocks",
                schema: "organization");

            migrationBuilder.DropColumn(
                name: "clock_skew_ms",
                schema: "organization",
                table: "terminals");

            migrationBuilder.DropColumn(
                name: "oldest_pending_at",
                schema: "organization",
                table: "terminals");

            migrationBuilder.DropColumn(
                name: "pending_operations",
                schema: "organization",
                table: "terminals");
        }
    }
}
