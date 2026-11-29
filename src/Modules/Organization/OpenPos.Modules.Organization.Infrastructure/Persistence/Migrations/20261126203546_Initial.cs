// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "organization");

            migrationBuilder.CreateTable(
                name: "branches",
                schema: "organization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    timezone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    fiscal_establishment_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_main = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_branches", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "currencies",
                schema: "organization",
                columns: table => new
                {
                    code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    minor_units = table.Column<int>(type: "integer", nullable: false),
                    symbol = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_currencies", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "registers",
                schema: "organization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ticket_prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    next_ticket_number = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    default_printer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_registers", x => x.id);
                    table.CheckConstraint("ck_registers_next_ticket_number", "next_ticket_number >= 1");
                    table.ForeignKey(
                        name: "fk_registers_branches_branch_id",
                        column: x => x.branch_id,
                        principalSchema: "organization",
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "business_settings",
                schema: "organization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    legal_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    trade_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    tax_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    country_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    base_currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    timezone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    locale = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    prices_include_tax = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    rounding_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cash_rounding_increment = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    logo_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    logo_mono_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    setup_completed = table.Column<bool>(type: "boolean", nullable: false),
                    currency_locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    require_discount_reason = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_business_settings", x => x.id);
                    table.ForeignKey(
                        name: "fk_business_settings_currencies_base_currency",
                        column: x => x.base_currency,
                        principalSchema: "organization",
                        principalTable: "currencies",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "currency_denominations",
                schema: "organization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    value = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_currency_denominations", x => x.id);
                    table.ForeignKey(
                        name: "fk_currency_denominations_currencies_currency_code",
                        column: x => x.currency_code,
                        principalSchema: "organization",
                        principalTable: "currencies",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "terminal_pairing_codes",
                schema: "organization",
                columns: table => new
                {
                    code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_terminal_pairing_codes", x => x.code_hash);
                    table.ForeignKey(
                        name: "fk_terminal_pairing_codes_registers_register_id",
                        column: x => x.register_id,
                        principalSchema: "organization",
                        principalTable: "registers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "terminals",
                schema: "organization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    device_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    platform = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    app_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    paired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_terminals", x => x.id);
                    table.ForeignKey(
                        name: "fk_terminals_registers_register_id",
                        column: x => x.register_id,
                        principalSchema: "organization",
                        principalTable: "registers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_branches_code",
                schema: "organization",
                table: "branches",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_branches_is_main",
                schema: "organization",
                table: "branches",
                column: "is_main",
                unique: true,
                filter: "is_main");

            migrationBuilder.CreateIndex(
                name: "ix_business_settings_base_currency",
                schema: "organization",
                table: "business_settings",
                column: "base_currency");

            migrationBuilder.CreateIndex(
                name: "ix_currency_denominations_currency_code_value_kind",
                schema: "organization",
                table: "currency_denominations",
                columns: new[] { "currency_code", "value", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_registers_branch_id_code",
                schema: "organization",
                table: "registers",
                columns: new[] { "branch_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_registers_ticket_prefix",
                schema: "organization",
                table: "registers",
                column: "ticket_prefix",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_terminal_pairing_codes_expires_at",
                schema: "organization",
                table: "terminal_pairing_codes",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_terminal_pairing_codes_register_id",
                schema: "organization",
                table: "terminal_pairing_codes",
                column: "register_id");

            migrationBuilder.CreateIndex(
                name: "ix_terminals_device_token_hash",
                schema: "organization",
                table: "terminals",
                column: "device_token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_terminals_register_id",
                schema: "organization",
                table: "terminals",
                column: "register_id");

            // Exactly one settings row per installation (CFG-01 RN-1).
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_business_settings_single_row ON organization.business_settings ((true));");

            // The restricted application role (created by the platform migration) needs DML on this schema; tables added by
            // later migrations of this module inherit the privileges through the default privileges.
            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA organization TO openpos_app;
                GRANT SELECT ON organization.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA organization TO openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA organization GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "business_settings",
                schema: "organization");

            migrationBuilder.DropTable(
                name: "currency_denominations",
                schema: "organization");

            migrationBuilder.DropTable(
                name: "terminal_pairing_codes",
                schema: "organization");

            migrationBuilder.DropTable(
                name: "terminals",
                schema: "organization");

            migrationBuilder.DropTable(
                name: "currencies",
                schema: "organization");

            migrationBuilder.DropTable(
                name: "registers",
                schema: "organization");

            migrationBuilder.DropTable(
                name: "branches",
                schema: "organization");
        }
    }
}
