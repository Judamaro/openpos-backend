// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cash");

            migrationBuilder.CreateTable(
                name: "cash_movement_reasons",
                schema: "cash",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requires_note = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_movement_reasons", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "cash_movements",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    reason_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    reference_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    reference_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reverses_id = table.Column<Guid>(type: "uuid", nullable: true),
                    authorized_by = table.Column<Guid>(type: "uuid", nullable: true),
                    is_automatic = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_movements", x => x.id);
                    table.CheckConstraint("ck_cash_movements_amount", "amount > 0");
                });

            migrationBuilder.CreateTable(
                name: "cash_session_counters",
                schema: "cash",
                columns: table => new
                {
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_session_counters", x => x.register_id);
                });

            migrationBuilder.CreateTable(
                name: "cash_session_entries",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payment_method_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind_snapshot = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    source_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_session_entries", x => x.id);
                    table.CheckConstraint("ck_cash_session_entries_amount", "amount > 0");
                });

            migrationBuilder.CreateTable(
                name: "cash_session_method_totals",
                schema: "cash",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_method_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expected_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    counted_amount = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    difference = table.Column<decimal>(type: "numeric(19,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_session_method_totals", x => new { x.session_id, x.payment_method_id });
                });

            migrationBuilder.CreateTable(
                name: "cash_sessions",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    opening_float = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    opening_breakdown = table.Column<string>(type: "jsonb", nullable: true),
                    suggested_float = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    opening_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    allow_shared = table.Column<bool>(type: "boolean", nullable: false),
                    blind_close = table.Column<bool>(type: "boolean", nullable: false),
                    closing_tolerance = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    closing_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closing_started_by = table.Column<Guid>(type: "uuid", nullable: true),
                    declared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    declared_by = table.Column<Guid>(type: "uuid", nullable: true),
                    counted_cash = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    closing_breakdown = table.Column<string>(type: "jsonb", nullable: true),
                    float_left = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    declared_method_counts = table.Column<string>(type: "jsonb", nullable: false),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expected_cash = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    cash_difference = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    closing_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "payment_methods",
                schema: "cash",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requires_reference = table.Column<bool>(type: "boolean", nullable: false),
                    opens_drawer = table.Column<bool>(type: "boolean", nullable: false),
                    plugin_provider = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    branch_ids = table.Column<Guid[]>(type: "uuid[]", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_methods", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "register_cash_settings",
                schema: "cash",
                columns: table => new
                {
                    register_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allow_shared_session = table.Column<bool>(type: "boolean", nullable: false),
                    blind_close = table.Column<bool>(type: "boolean", nullable: false),
                    opening_difference_threshold = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    closing_tolerance = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    withdrawal_approval_threshold = table.Column<decimal>(type: "numeric(19,4)", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_register_cash_settings", x => x.register_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_reverses_id",
                schema: "cash",
                table: "cash_movements",
                column: "reverses_id",
                unique: true,
                filter: "reverses_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_cash_movements_session_id_number",
                schema: "cash",
                table: "cash_movements",
                columns: new[] { "session_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cash_session_entries_payment_method_id",
                schema: "cash",
                table: "cash_session_entries",
                column: "payment_method_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_session_entries_session_id",
                schema: "cash",
                table: "cash_session_entries",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_cash_session_entries_source_type_source_id_type_seq",
                schema: "cash",
                table: "cash_session_entries",
                columns: new[] { "source_type", "source_id", "type", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cash_sessions_opened_at",
                schema: "cash",
                table: "cash_sessions",
                column: "opened_at");

            migrationBuilder.CreateIndex(
                name: "ix_cash_sessions_opened_by_opened_at",
                schema: "cash",
                table: "cash_sessions",
                columns: new[] { "opened_by", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ix_cash_sessions_register_id",
                schema: "cash",
                table: "cash_sessions",
                column: "register_id",
                unique: true,
                filter: "status IN ('OPEN', 'CLOSING')");

            migrationBuilder.CreateIndex(
                name: "ix_cash_sessions_register_id_number",
                schema: "cash",
                table: "cash_sessions",
                columns: new[] { "register_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payment_methods_code",
                schema: "cash",
                table: "payment_methods",
                column: "code",
                unique: true);
            // Reference data: the default payment methods (PAG-01) and the reasons of cash movements (CAJ-04 RN-1).
            migrationBuilder.Sql(OpenPos.Modules.Cash.Infrastructure.Persistence.CashSeed.PaymentMethodsSql);
            migrationBuilder.Sql(OpenPos.Modules.Cash.Infrastructure.Persistence.CashSeed.MovementReasonsSql);

            // The restricted application role (created by the platform migration) needs DML on this schema; tables added by later
            // migrations of this module inherit the privileges through the default privileges. The ledger and the movements are
            // append-only: the application role may read and insert them but never update or delete them.
            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA cash TO openpos_app;
                GRANT SELECT ON cash.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA cash TO openpos_app;
                REVOKE UPDATE, DELETE ON cash.cash_session_entries FROM openpos_app;
                REVOKE UPDATE, DELETE ON cash.cash_movements FROM openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA cash GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cash_movement_reasons",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "cash_movements",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "cash_session_counters",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "cash_session_entries",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "cash_session_method_totals",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "cash_sessions",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "payment_methods",
                schema: "cash");

            migrationBuilder.DropTable(
                name: "register_cash_settings",
                schema: "cash");
        }
    }
}
