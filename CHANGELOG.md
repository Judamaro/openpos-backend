# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0] - 2026-12-03

First MVP of the OpenPOS backend (.NET 10, PostgreSQL 17, modular monolith, REST API under `/api/v1`).

Breaking changes: none (first release). Migrations: the initial schema of every module, applied by `pos migrate` (the one-shot
`migrate` service of the Docker Compose stack runs it on every `docker compose up`). Migrations are forward-only.

### Added

- Modules: Platform (audit trail with hash chain, backups, full data export, assets, outbox/inbox, idempotency), Organization
  (setup wizard, business, branches, registers, terminals), Identity (users, roles and permissions, password and PIN login,
  refresh-token rotation, supervisor override, API keys), Catalog (products, variants, taxes, CSV import/export, POS search),
  Inventory (stock ledger, adjustments, low-stock alerts), Cash (sessions, movements, closing), Customers, Sales (pricing
  engine, cart, discounts, checkout, payments, void, receipts) and Reporting (sales and payment reports, dashboard, PDF/CSV exports).
- Encrypted backups and restore with maintenance mode, available from the API and the `pos` command line (`migrate`, `backup`,
  `restore`, `export-all`).
- OpenAPI 3.1 document with Scalar documentation, Problem Details (RFC 9457) errors with stable codes, idempotency keys,
  `If-Match` optimistic concurrency and per-IP and per-key rate limiting.
- Docker images (API with the CLI, and worker) and a Docker Compose stack with a least-privilege database role.
- Product versioning from git tags (MinVer): `GET /api/v1/system/version`, `pos --version`, the OpenAPI `info.version`, OCI image
  labels and the `core_version` of every backup.
- Optional `card_brand` (VISA, MASTERCARD, AMEX, DINERS, DISCOVER, JCB, OTHER; card methods only) and `last4` (exactly four digits) on
  payments, returned in the sale and receipt data (PAG-05).
- `GET /api/v1/imports/{id}/rows`: row-by-row result of a CSV import validation (valid, error and warning rows with their values and
  issues), keyset-paged, stored in `catalog.import_job_rows` until the job is applied (CAT-03).
- Standard audit columns (`created_at`, `updated_at`, `created_by`, `version`) on the remaining editable tables (catalogs, join tables,
  settings, sale and adjustment lines), one migration per module, and a schema convention test that fails when a table lacks them
  unless it is a reviewed exemption (ledgers, projections, counters, infrastructure).

- `?sort=` on the paginated lists (products, sales, customer sales, stock, stock movements, adjustments, alerts, discrepancies, users,
  audit and backups), documented per endpoint in the OpenAPI `sort` parameter.

- `pos import-full`: loads an export-all bundle (plain or password-encrypted) into a fresh installation after validating it (format, core
  version, SHA-256 and row counts, columns), in one transaction with maintenance mode on; creates the administrator given on the command line,
  leaves imported users to be reset by an administrator (new `PASSWORD_RESET_REQUIRED` login error), skips API keys and the audit log and records
  `system.data.imported` (and the `system.data_imported` event). New error `IMPORT_TARGET_NOT_FRESH`. The export manifest gains `schema_version`.

### Changed

- Every paginated list answers a malformed cursor, or one used with a different sort, with `400 VALIDATION_FAILED` on `cursor` and code
  `invalid_cursor` (before, the catalog, inventory and identity lists ignored it and the audit and backup lists used the code `invalid`).
  Cursors issued by earlier builds are no longer accepted.
- The sales search filter `reference_last4` also matches the `last4` of a card payment.
- The role test asserts the exact Annex A permission set of the supervisor and the full permission list of the admin by content.
- `GET /api/v1/pos/search` resolves the SKU, full-text and substring matches with their own indexes before ranking; p95 with 50,000
  variants drops from about 228 ms to about 30 ms (target 150 ms). Same results and ordering.
- `GET /api/v1/pos/search` with a query of fewer than three characters matches SKU prefixes and name or brand word prefixes only (CAT-04 RN-3); the
  substring match inside a word needs three characters, because the trigram index cannot serve shorter ones and scanning it took about 200 ms.
- The API and worker images include `libgssapi-krb5-2`, so the `pos` command line no longer logs "Cannot load library
  libgssapi_krb5.so.2" on every connection, and the command line ships its own `appsettings.json` that keeps EF Core SQL logs at
  Warning.
- `pos import-full` is atomic: the load, the administrator, the audit entry, the setup flag and the event commit in one transaction, the asset
  files are staged and verified first and published only after the commit, and the import takes the same lock as the setup wizard and re-checks that
  the installation is fresh under it. Asset paths in a bundle manifest that are rooted, contain `..`, backslashes or empty segments are refused
  during validation, a manifest without `core_version`, `counts` or `files` is refused, and the decrypted temporary copy is readable by its owner only.
- `pos export-all` no longer exports `platform.rate_limit_counters`.
- The rate limiter stops writing to the database once a client has used its requests of the minute, and the in-memory store keys its counters by window.
- A card brand of a payment must be exactly one brand name (`VISA,AMEX` and `1` are rejected).

[Unreleased]: https://github.com/openpos-dev/openpos-backend/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/openpos-dev/openpos-backend/releases/tag/v0.1.0
