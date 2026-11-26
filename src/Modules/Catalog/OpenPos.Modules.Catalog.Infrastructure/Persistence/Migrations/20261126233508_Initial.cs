// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "import_jobs",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    total_rows = table.Column<int>(type: "integer", nullable: false),
                    valid_rows = table.Column<int>(type: "integer", nullable: false),
                    error_rows = table.Column<int>(type: "integer", nullable: false),
                    warning_rows = table.Column<int>(type: "integer", nullable: false),
                    created_rows = table.Column<int>(type: "integer", nullable: false),
                    updated_rows = table.Column<int>(type: "integer", nullable: false),
                    unchanged_rows = table.Column<int>(type: "integer", nullable: false),
                    file_asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    error_report_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    failure_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    options = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_jobs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sku_sequences",
                schema: "catalog",
                columns: table => new
                {
                    prefix = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    last_value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sku_sequences", x => x.prefix);
                });

            migrationBuilder.CreateTable(
                name: "tax_profiles",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_profiles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tax_rates",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(9,6)", nullable: false),
                    is_compound = table.Column<bool>(type: "boolean", nullable: false),
                    fiscal_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: true),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_rates", x => x.id);
                    table.CheckConstraint("ck_tax_rates_period", "valid_to IS NULL OR valid_from IS NULL OR valid_to >= valid_from");
                });

            migrationBuilder.CreateTable(
                name: "variant_sales_stats",
                schema: "catalog",
                columns: table => new
                {
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    units_30d = table.Column<decimal>(type: "numeric(19,3)", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_variant_sales_stats", x => x.variant_id);
                });

            migrationBuilder.CreateTable(
                name: "categories",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    code_prefix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    tax_profile_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categories", x => x.id);
                    table.ForeignKey(
                        name: "fk_categories_categories_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "catalog",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_categories_tax_profiles_tax_profile_id",
                        column: x => x.tax_profile_id,
                        principalSchema: "catalog",
                        principalTable: "tax_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tax_profile_rates",
                schema: "catalog",
                columns: table => new
                {
                    profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tax_profile_rates", x => new { x.profile_id, x.rate_id });
                    table.ForeignKey(
                        name: "fk_tax_profile_rates_tax_profiles_profile_id",
                        column: x => x.profile_id,
                        principalSchema: "catalog",
                        principalTable: "tax_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tax_profile_rates_tax_rates_rate_id",
                        column: x => x.rate_id,
                        principalSchema: "catalog",
                        principalTable: "tax_rates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "products",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tax_profile_id = table.Column<Guid>(type: "uuid", nullable: true),
                    track_stock = table.Column<bool>(type: "boolean", nullable: false),
                    sell_by = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    uom = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    allow_zero_price = table.Column<bool>(type: "boolean", nullable: false),
                    allow_negative_stock = table.Column<bool>(type: "boolean", nullable: false),
                    no_discount = table.Column<bool>(type: "boolean", nullable: false),
                    image_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_products", x => x.id);
                    table.ForeignKey(
                        name: "fk_products_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "catalog",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_tax_profiles_tax_profile_id",
                        column: x => x.tax_profile_id,
                        principalSchema: "catalog",
                        principalTable: "tax_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_variants",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_suffix = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    price = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    low_stock_threshold = table.Column<decimal>(type: "numeric(19,3)", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_variants", x => x.id);
                    table.CheckConstraint("ck_product_variants_price", "price >= 0 AND cost >= 0");
                    table.ForeignKey(
                        name: "fk_product_variants_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_history",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    old_price = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    new_price = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    old_cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    new_cost = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_price_history_variants_variant_id",
                        column: x => x.variant_id,
                        principalSchema: "catalog",
                        principalTable: "product_variants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "variant_barcodes",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    symbology = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_variant_barcodes", x => x.id);
                    table.ForeignKey(
                        name: "fk_variant_barcodes_product_variants_variant_id",
                        column: x => x.variant_id,
                        principalSchema: "catalog",
                        principalTable: "product_variants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_categories_parent_id",
                schema: "catalog",
                table: "categories",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_categories_tax_profile_id",
                schema: "catalog",
                table: "categories",
                column: "tax_profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_import_jobs_status",
                schema: "catalog",
                table: "import_jobs",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_price_history_variant_id_changed_at",
                schema: "catalog",
                table: "price_history",
                columns: new[] { "variant_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_product_variants_product_id",
                schema: "catalog",
                table: "product_variants",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_variants_updated_at",
                schema: "catalog",
                table: "product_variants",
                column: "updated_at");

            migrationBuilder.CreateIndex(
                name: "ix_products_category_id",
                schema: "catalog",
                table: "products",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_tax_profile_id",
                schema: "catalog",
                table: "products",
                column: "tax_profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_updated_at",
                schema: "catalog",
                table: "products",
                column: "updated_at");

            migrationBuilder.CreateIndex(
                name: "ix_tax_profile_rates_rate_id",
                schema: "catalog",
                table: "tax_profile_rates",
                column: "rate_id");

            migrationBuilder.CreateIndex(
                name: "ix_tax_profiles_is_default",
                schema: "catalog",
                table: "tax_profiles",
                column: "is_default",
                unique: true,
                filter: "is_default");

            migrationBuilder.CreateIndex(
                name: "ix_variant_barcodes_code",
                schema: "catalog",
                table: "variant_barcodes",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_variant_barcodes_variant_id",
                schema: "catalog",
                table: "variant_barcodes",
                column: "variant_id");
            // Search (CAT-04): extensions, an immutable wrapper around unaccent (required to index expressions) and the indexes behind
            // prefix-per-word full-text search and substring search over name + brand and the SKU.
            migrationBuilder.Sql(
                """
                CREATE EXTENSION IF NOT EXISTS unaccent;
                CREATE EXTENSION IF NOT EXISTS pg_trgm;

                CREATE OR REPLACE FUNCTION catalog.immutable_unaccent(input text) RETURNS text
                    LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
                    AS $$ SELECT public.unaccent('public.unaccent'::regdictionary, input) $$;

                CREATE UNIQUE INDEX ix_product_variants_sku_lower ON catalog.product_variants (lower(sku)) WHERE deleted_at IS NULL;
                CREATE INDEX ix_product_variants_sku_prefix ON catalog.product_variants (lower(sku) text_pattern_ops) WHERE deleted_at IS NULL;
                CREATE INDEX ix_products_search_tsv ON catalog.products
                    USING gin (to_tsvector('simple', catalog.immutable_unaccent(lower(name || ' ' || coalesce(brand, '')))))
                    WHERE deleted_at IS NULL;
                CREATE INDEX ix_products_name_trgm ON catalog.products
                    USING gin (catalog.immutable_unaccent(lower(name)) gin_trgm_ops) WHERE deleted_at IS NULL;
                """);

            // The restricted application role (created by the platform migration) needs DML on this schema; tables added by
            // later migrations of this module inherit the privileges through the default privileges.
            migrationBuilder.Sql(
                """
                GRANT USAGE ON SCHEMA catalog TO openpos_app;
                GRANT SELECT ON catalog.__ef_migrations_history TO openpos_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA catalog TO openpos_app;
                GRANT EXECUTE ON FUNCTION catalog.immutable_unaccent(text) TO openpos_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA catalog GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO openpos_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_jobs",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "price_history",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "sku_sequences",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "tax_profile_rates",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "variant_barcodes",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "variant_sales_stats",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "tax_rates",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "product_variants",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "products",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "categories",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "tax_profiles",
                schema: "catalog");
        }
    }
}
