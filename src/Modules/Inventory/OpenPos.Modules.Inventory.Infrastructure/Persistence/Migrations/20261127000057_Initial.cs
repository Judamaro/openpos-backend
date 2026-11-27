// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "inventory");

            migrationBuilder.CreateTable(
                name: "adjustment_reasons",
                schema: "inventory",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requires_note = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adjustment_reasons", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "inventory_settings",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    adjustment_approval_threshold = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_settings", x => x.id);
                    table.CheckConstraint("ck_inventory_settings_single_row", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "stock_adjustment_counters",
                schema: "inventory",
                columns: table => new
                {
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_adjustment_counters", x => x.branch_id);
                });

            migrationBuilder.CreateTable(
                name: "stock_adjustments",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    reverses_id = table.Column<Guid>(type: "uuid", nullable: true),
                    posted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    total_value = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_adjustments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stock_alerts",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    threshold = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    on_hand_at_trigger = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    triggered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cleared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dismissed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    dismissed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_alerts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stock_discrepancies",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity_short = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolution_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_discrepancies", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stock_levels",
                schema: "inventory",
                columns: table => new
                {
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    on_hand = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    reserved = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    avg_cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    low_stock_threshold = table.Column<decimal>(type: "numeric(19,3)", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_levels", x => new { x.branch_id, x.variant_id });
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    source_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    offline_origin = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => x.id);
                    table.CheckConstraint("ck_stock_movements_quantity", "quantity <> 0");
                });

            migrationBuilder.CreateTable(
                name: "stock_adjustment_lines",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    adjustment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity_delta = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,4)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_adjustment_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_stock_adjustment_lines_stock_adjustments_adjustment_id",
                        column: x => x.adjustment_id,
                        principalSchema: "inventory",
                        principalTable: "stock_adjustments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_adjustment_lines_adjustment_id",
                schema: "inventory",
                table: "stock_adjustment_lines",
                column: "adjustment_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_adjustments_branch_id_number",
                schema: "inventory",
                table: "stock_adjustments",
                columns: new[] { "branch_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_adjustments_reverses_id",
                schema: "inventory",
                table: "stock_adjustments",
                column: "reverses_id",
                unique: true,
                filter: "reverses_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_stock_alerts_branch_id_status",
                schema: "inventory",
                table: "stock_alerts",
                columns: new[] { "branch_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_alerts_branch_id_variant_id",
                schema: "inventory",
                table: "stock_alerts",
                columns: new[] { "branch_id", "variant_id" },
                unique: true,
                filter: "status = 'ACTIVE'");

            migrationBuilder.CreateIndex(
                name: "ix_stock_discrepancies_branch_id_status",
                schema: "inventory",
                table: "stock_discrepancies",
                columns: new[] { "branch_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_discrepancies_sale_id",
                schema: "inventory",
                table: "stock_discrepancies",
                column: "sale_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_levels_variant_id",
                schema: "inventory",
                table: "stock_levels",
                column: "variant_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_branch_id_type_created_at",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "branch_id", "type", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_branch_id_variant_id_created_at_id",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "branch_id", "variant_id", "created_at", "id" },
                descending: new[] { false, false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_source_type_source_id",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "source_type", "source_id" });

            // Reference data (INV-01 RN-2) and the default settings (RN-7: approval above 500,000).
            migrationBuilder.Sql(
                """
                INSERT INTO inventory.adjustment_reasons (code, name, direction, requires_note, status, sort_order) VALUES
                    ('DAMAGE', 'Daño', 'OUT', false, 'ACTIVE', 1),
                    ('EXPIRY', 'Vencimiento', 'OUT', false, 'ACTIVE', 2),
                    ('THEFT', 'Robo o pérdida', 'OUT', false, 'ACTIVE', 3),
                    ('INTERNAL_USE', 'Consumo interno', 'OUT', false, 'ACTIVE', 4),
                    ('CORRECTION', 'Corrección', 'BOTH', false, 'ACTIVE', 5),
                    ('OTHER', 'Otro', 'BOTH', true, 'ACTIVE', 6)
                ON CONFLICT (code) DO NOTHING;

                INSERT INTO inventory.inventory_settings (id, adjustment_approval_threshold, updated_at)
                VALUES (1, 500000, now())
                ON CONFLICT (id) DO NOTHING;
                """);

            // The restricted application role (created by the platform migration) needs DML on this schema; tables added by later
            // migrations of this module inherit the privileges through the default privileges. The ledger is append-only: the
            // application role may read and insert movements but never update or delete them.
            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA inventory TO openpos_app;
                GRANT SELECT ON inventory.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA inventory TO openpos_app;
                REVOKE UPDATE, DELETE ON inventory.stock_movements FROM openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA inventory GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "adjustment_reasons",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "inventory_settings",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_adjustment_counters",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_adjustment_lines",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_alerts",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_discrepancies",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_levels",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_adjustments",
                schema: "inventory");
        }
    }
}
