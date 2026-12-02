# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

First MVP of the OpenPOS backend (.NET 10, PostgreSQL 17, modular monolith, REST API under `/api/v1`).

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

[Unreleased]: https://github.com/openpos-dev/openpos-backend/commits/main
