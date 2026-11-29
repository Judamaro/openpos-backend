// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "customers");

            migrationBuilder.CreateTable(
                name: "customers",
                schema: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    document_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    document_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    phone_e164 = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tax_regime = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    marketing_opt_in = table.Column<bool>(type: "boolean", nullable: false),
                    privacy_policy_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    consent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    is_system = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    anonymized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fiscal_data = table.Column<string>(type: "jsonb", nullable: true),
                    search_text = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customers", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customers_document_type_document_number",
                schema: "customers",
                table: "customers",
                columns: new[] { "document_type", "document_number" },
                unique: true,
                filter: "document_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customers_phone_e164",
                schema: "customers",
                table: "customers",
                column: "phone_e164",
                unique: true,
                filter: "phone_e164 IS NOT NULL");
            // Search and uniqueness that EF cannot express: trigram index over the folded search text (substring search that keeps up with
            // a large customer base) and the unique index on lower(email) (CLI-01 RN-2).
            migrationBuilder.Sql(
                """
                CREATE EXTENSION IF NOT EXISTS pg_trgm;
                CREATE INDEX ix_customers_search_text_trgm ON customers.customers USING gin (search_text gin_trgm_ops);
                CREATE UNIQUE INDEX ix_customers_email_lower ON customers.customers (lower(email)) WHERE email IS NOT NULL;
                """);

            // The system customer "Consumidor final" (CLI-01 RN-5).
            migrationBuilder.Sql(OpenPos.Modules.Customers.Infrastructure.Persistence.CustomersSeed.SystemCustomerSql);

            // The restricted application role (created by the platform migration) needs DML on this schema; tables added by later
            // migrations of this module inherit the privileges through the default privileges.
            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA customers TO openpos_app;
                GRANT SELECT ON customers.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA customers TO openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA customers GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customers",
                schema: "customers");
        }
    }
}
