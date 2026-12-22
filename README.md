# OpenPOS Backend

Open-source point-of-sale backend, self-hosted, for **one business with several branches**: sales, payments, cash sessions,
inventory, catalog, customers and reports for small and medium retail. Built with .NET 10 and PostgreSQL 17 as a modular monolith
(Clean Architecture per module), exposing a documented REST API (`/api/v1`, OpenAPI 3.1).

* Licensed under the **AGPL-3.0-or-later** (see [LICENSE](LICENSE)).
* No card data is ever stored or processed: see the PCI section of [SECURITY.md](SECURITY.md).
* The design documents (specification, architecture plan, decision records) are kept outside this repository.

## Quickstart

```bash
git clone https://github.com/Judamaro/openpos-backend.git && cd openpos-backend
cp .env.example .env
# edit .env: set the secrets listed in "Secrets" below (at least the three required ones, plus the backup key)
docker compose up -d
```

The API answers at `http://localhost:8080/api/v1` and the interactive documentation (Scalar) at `http://localhost:8080/docs`.
See [Secrets](#secrets) for what each secret is and how to generate it, and [Running with Docker](#running-with-docker) for the services, the volumes and the first-run wizard.

## Architecture

Modular monolith. Every module is made of four projects (Domain, Application, Contracts, Infrastructure) and owns one PostgreSQL
schema. Dependencies point inwards and modules talk to each other only through the Contracts of the other module:

```
openpos-backend
├── .config/dotnet-tools.json         dotnet-ef (pinned) for the migrations
├── .editorconfig
├── .env.example                      Variables of docker-compose.yml with comments
├── CODE_OF_CONDUCT.md · CONTRIBUTING.md · GOVERNANCE.md · LICENSE · SECURITY.md
├── Directory.Build.props             net10.0, nullable, warnings as errors, XML documentation
├── Directory.Packages.props          Central package management
├── OpenPos.slnx                      Solution
├── global.json                       SDK 10.0.1xx and the Microsoft Testing Platform test runner
├── docker-compose.yml                db + migrate + api + worker
├── deploy/docker/                    Dockerfile.api (API + the `pos` CLI) and Dockerfile.worker
├── scripts/                          check-style.sh, check-spdx.sh, add-spdx.sh, build-compromised-passwords.py
├── src/
│   ├── BuildingBlocks/
│   │   ├── OpenPos.SharedKernel/             Entity/AggregateRoot, Result and Error, ErrorCodes catalog, PermissionCodes,
│   │   │                                     value objects (Money, Quantity, Sku, Barcode...), rounding, IClock, PAN detector
│   │   ├── OpenPos.Application.Abstractions/ Ports: IDispatcher, command/query/event handlers, IUnitOfWork/IDbSession,
│   │   │                                     IEventBus, IAuditLog, IIdempotencyStore, IScheduledJob, ICurrentActor, cursor paging
│   │   ├── OpenPos.Infrastructure/           Dispatcher and decorators, DbSession, ModuleDbContext, outbox/inbox processor,
│   │   │                                     idempotency store, audit hash chain, migration runner, JWT, password hashing,
│   │   │                                     tabular (CSV/PDF) exporter, background services
│   │   └── OpenPos.Web/                      HTTP plumbing: middleware (request id, exceptions, setup gate, maintenance,
│   │                                         authorization, rate limit), Problem Details, ETag/If-Match, OpenAPI, JSON conventions
│   ├── Modules/<Module>/
│   │   ├── OpenPos.Modules.<Module>.Domain/          Aggregates, value objects, state machines, domain errors (no I/O)
│   │   ├── OpenPos.Modules.<Module>.Application/     Commands, queries, handlers, validators, ports (persistence, other modules)
│   │   ├── OpenPos.Modules.<Module>.Contracts/       What other modules may use: interfaces, DTOs, integration event payloads
│   │   └── OpenPos.Modules.<Module>.Infrastructure/  EF Core DbContext and migrations, Dapper queries, endpoints,
│   │                                                 consumers, jobs, the IModuleInstaller of the module
│   └── Hosts/
│       ├── OpenPos.Api/                      ASP.NET Core host: composes the modules, middleware, OpenAPI, health checks
│       ├── OpenPos.Worker/                   Outbox dispatch loop and scheduled jobs
│       └── OpenPos.Cli/                      `pos` command: migrate, backup, restore, export-all, import-full
└── tests/
    ├── OpenPos.SharedKernel.Tests/           Unit tests of the building blocks
    ├── OpenPos.Modules.<Module>.Tests/       Unit tests of the domain and application of each module
    ├── OpenPos.ArchitectureTests/            Dependency, endpoint and convention rules
    └── OpenPos.IntegrationTests/             Real API host + PostgreSQL 17 (Testcontainers)
```

| Module | PostgreSQL schema | Responsibility |
| --- | --- | --- |
| Platform | `platform` | Outbox, inbox, idempotency keys, hash-chained audit log, assets, backups and restore, audit archives, system state, full export |
| Organization | `organization` | First-run setup, business settings, currencies, branch and register administration (ticket numbering and retired prefixes), terminals and pairing |
| Identity | `identity` | Users, roles and permissions, password and PIN login, refresh rotation, supervisor overrides, API keys, security policy |
| Catalog | `catalog` | Categories, products and variants, barcodes, tax rates and profiles, CSV import/export, POS lookup and search |
| Inventory | `inventory` | Stock levels and the append-only stock ledger, adjustments, physical counts, transfers between branches, low-stock alerts, discrepancies |
| Cash | `cash` | Payment methods, cash sessions (open, declare, close, Z report), cash movements and the session ledger |
| Customers | `customers` | Customer directory, purchase history and statistics, anonymization |
| Purchasing | `purchasing` | Suppliers and their products, purchase orders, goods receipts that enter the stock |
| Sales | `sales` | Cart, parked and split sales, pricing engine, discounts, checkout and payments, voids, receipts, printers and print templates |
| Reporting | `reporting` | Sales and payment facts, reports (sales, payments, margin, inventory valuation), dashboard, asynchronous export jobs |
| Integrations | `integrations` | Webhook subscriptions and signed deliveries with retries, and out-of-process plugins installed from signed registries (service accounts, hooks, settings) |
| Sync | `sync` | Offline support: the signed offline bundle, the idempotent push and pull of the offline queue, the conflicts inbox and the id aliases (see [Offline and sync](#offline-and-sync)) |

Layer and module rules, enforced by `tests/OpenPos.ArchitectureTests` for every `OpenPos.Modules.*` assembly:

```mermaid
flowchart LR
    SK["SharedKernel"]
    ABS["Application.Abstractions"]
    INF["BuildingBlocks Infrastructure"]
    WEB["BuildingBlocks Web"]
    subgraph Module["Each module"]
        Domain["Domain"]
        Contracts["Contracts"]
        Application["Application"]
        Infrastructure["Infrastructure"]
    end
    Other["Contracts of the other modules"]
    Hosts["Hosts: Api, Worker, Cli"]

    Domain --> SK
    Contracts --> SK
    ABS --> SK
    Application --> Domain
    Application --> Contracts
    Application --> ABS
    Application --> Other
    Infrastructure --> Application
    Infrastructure --> Domain
    Infrastructure --> Contracts
    Infrastructure --> ABS
    Infrastructure --> INF
    Infrastructure --> WEB
    Infrastructure --> Other
    INF --> ABS
    WEB --> ABS
    Hosts --> Infrastructure
    Hosts --> INF
    Hosts --> WEB
```

The rules in words: Domain depends on SharedKernel only (no EF Core, ASP.NET, Dapper or Npgsql), Contracts depend on SharedKernel
only, Application never touches persistence or the web, no module references the Domain, Application or Infrastructure of
another module, and the hosts reference the Infrastructure project of each module (never its Domain or Application). The
SharedKernel has no third-party dependency, and `BuildingBlocks Infrastructure` and `BuildingBlocks Web` do not reference each other
nor any module. The same tests check that every endpoint declares its access policy, that card-data names appear nowhere in the
types or the database model, and that every module installer is listed in the three hosts.

### Request pipeline

Middleware order of the API host (`Program.cs`):

1. `RequestIdMiddleware`: takes `X-Request-Id` from the request (when acceptable) or generates one, and echoes it in the response.
2. `ExceptionHandlingMiddleware`: renders every exception as Problem Details.
3. CORS (`Cors:AllowedOrigins`).
4. `MaintenanceModeMiddleware`: `503 MAINTENANCE_MODE` for everything but `/health*` while a restore runs.
5. `SetupGateMiddleware`: `423 SETUP_REQUIRED` until the first-run wizard is completed.
6. Routing and authentication (JWT, or API key when the header starts with `Bearer pos_sk_`).
7. `TokenStaleMiddleware` and `ActorContextMiddleware`: reject tokens issued before a permission change (`401 TOKEN_STALE`) and load the
   actor with its permissions, branch scope and limits.
8. `PermissionAuthorizationMiddleware`: every endpoint declares `RequirePermission`, `RequireAuthenticatedUser` or `AllowAnonymousPublic`
   (an endpoint without a policy is denied). A sensitive permission can be satisfied with `X-Override-Token`.
9. `RateLimitMiddleware` (per IP on public endpoints, per key on API keys) and `DeprecationMiddleware`.
10. Endpoint: builds a command or query and sends it to the dispatcher.

Dispatcher pipeline (`IDispatcher`, a small custom mediator). Decorators wrap the handler, the first one is the outermost:

1. `LoggingDecorator`: duration and error code of every request.
2. `PermissionDenialDecorator`: records every `403` result in the audit log on its own short transaction, after the rollback.
3. `ValidationDecorator`: FluentValidation validators and client-generated id checks (`400 VALIDATION_FAILED` with `errors[]`).
4. `SensitiveDataDecorator`: rejects free-text fields that contain a card number (`422 SENSITIVE_DATA_REJECTED`).
5. `IdempotencyDecorator`: commands with an `Idempotency-Key` (see [Idempotency](#idempotency)).
6. `TransactionDecorator`: opens a `ReadCommitted` transaction around every command, commits on success and rolls back on a failed
   `Result` or an exception. Queries run without it.

### Atomicity across modules

A request, job or event delivery has one scoped `DbSession` that holds a single `NpgsqlConnection` and one transaction. Every
module `DbContext`, every Dapper query and the outbox, audit and idempotency writes enlist in that same transaction. Modules call
each other only through the interfaces of the other module's Contracts (for example `ICashLedger`, `IInventoryLedger`,
`ITicketNumberAllocator`, `ICatalogReader`), which run on the same session, so checking out a sale updates stock, cash ledger,
ticket counter, sale and outbox atomically: either everything commits or nothing does. A nested `BeginAsync` joins the open
transaction and only the outermost scope commits.

### Outbox and inbox

Modules publish integration events with `IEventBus`, which inserts a row in `platform.outbox` inside the business transaction, so
an event exists only if the change committed. The Worker polls the outbox (`OutboxDispatcherService`): each event is delivered in its own
transaction, claimed with `SELECT ... FOR UPDATE SKIP LOCKED` so replicas never share an event. For every handler registered for
the event type, a row in `platform.inbox (event_id, handler)` gives per-handler idempotency (`ON CONFLICT DO NOTHING`), and the
handler's effects commit together with the inbox row. A failure rolls the handler back and schedules a retry with exponential
backoff (5 s doubling up to 5 min, at most 10 attempts, see `Outbox:*`). Consumers today: customer statistics, per-variant
sales statistics and the reporting facts. See the [dispatch diagram](#integration-event-dispatch).

### Design patterns

CQRS with a custom dispatcher, Decorator pipeline (logging, denial audit, validation, card-number scan, idempotency, transaction),
Unit of Work and shared `DbSession` (one connection and transaction per scope), Repository for aggregates (EF Core), Dapper for
set-based queries, Result pattern (`Result<T>` and `Error` with a stable code catalog), Strategy (`ITaxIdValidator` per country,
`ITaxTemplateProvider`, `ITicketRenderer` for text and ESC/POS, `IReportDefinition` and `IExportBundleDefinition`), State machines
(`Sale`: DRAFT to COMPLETED to VOIDED or DRAFT to DISCARDED; `CashSession`: OPEN, CLOSING, CLOSED; import jobs and export jobs),
Transactional Outbox and Inbox, Options pattern (validated on start for JWT), Adapter and ports (Application ports implemented in
Infrastructure, Contracts between modules), Null Object for contracts of modules that may be absent (`NullSalesSessionProbe`,
`NullStockAvailabilityQuery`, `NoOpFiscalVoidHook`), Optimistic concurrency (`version` column), Hash chain (audit log), DI
extension methods and `IModuleInstaller` per module.

## Data model

Conventions: table and column names are `snake_case`, every module owns its schema, ids are UUID (UUIDv7 when generated by the
server; some commands accept a client-generated UUIDv7 `id` so offline clients can create records), timestamps are `timestamptz` in UTC,
money is `numeric(19,4)` and quantities `numeric(19,3)`, and aggregates carry an integer `version` used as optimistic concurrency token
and exposed as `ETag`. The tables below list the main columns only. Each schema also holds the EF Core `__ef_migrations_history`.

Every business table also has the standard audit columns `created_at`, `updated_at` (both `timestamptz`, default `now()`), `created_by` (`uuid`,
`NULL` means the system) and `version` (`integer`, default 1; incremented on every update), stamped by `ModuleDbContext`. Catalogs, join tables and
singleton settings keep their natural key (no extra `id`). Ledgers, projections, counters and infrastructure tables are exempt; the reviewed list
is in `SchemaConventionTests` (see ADR 0011, F9c), which fails when a table lacks the columns.

**Append-only ledgers**: `inventory.stock_movements`, `cash.cash_session_entries`, `cash.cash_movements` and `platform.audit_log` are
insert-only for the application role, and `sales.payments` only allows updating `status` and `updated_at`. A correction is a new reversing row.

### `platform`

| Table | Main columns |
| --- | --- |
| `outbox` | id, type, occurred_at, branch_id, actor_id, payload (`jsonb`), schema_version, dispatched_at, attempts, last_error, next_attempt_at |
| `inbox` | event_id, handler, processed_at (unique per event and handler) |
| `idempotency_keys` | key, request_hash, status_code, response_body, created_at |
| `audit_log` | id, created_at, seq, actor_id, authorized_by, terminal_id, branch_id, ip, action, entity_type, entity_id, before, after, request_id, prev_hash, hash. Partitioned by month; each row hashes the previous one (SHA-256 chain) |
| `audit_archives` | id, partition, range_from, range_to, row_count, asset_id, sha256, signature |
| `assets` | id, content_type, size, sha256, path (files live in the asset store folder) |
| `backups` | id, kind (`MANUAL`, `SCHEDULED`, `PRE_RESTORE`), status, started_at, finished_at, size_bytes, checksum, file_name, core_version, schema_version, error |
| `backup_settings` | schedule_hour, retention_daily, retention_weekly, retention_monthly, destination_path, test_restore_enabled |
| `system_state` | key, value (`setup_completed`, maintenance mode) |

### `organization`

| Table | Main columns |
| --- | --- |
| `business_settings` | legal_name, trade_name, tax_id, country_code, base_currency, timezone, locale, prices_include_tax, rounding_mode, cash_rounding_increment, logo_asset_id, currency_locked_at, version |
| `currencies`, `currency_denominations` | ISO 4217 reference data: code, name, minor_units, symbol; bills and coins per currency |
| `branches` | id, code, name, address, phone, timezone, fiscal_establishment_code, status, is_main, version |
| `registers` | id, branch_id, code, name, ticket_prefix, next_ticket_number, status, version |
| `terminals` | id, register_id, name, device_token_hash, platform, last_seen_at, status, paired_at, revoked_at, clock_skew_ms, pending_operations, oldest_pending_at (the last two come from the heartbeat) |
| `ticket_number_blocks` | id, register_id, terminal_id, prefix, range_from, range_to, used numbers, issued_at, exhausted_at, closed_at: the ranges of ticket numbers reserved for offline sales |
| `terminal_pairing_codes` | code_hash, register_id, expires_at, used_at |
| `retired_ticket_prefixes` | prefix (unique ignoring case), register_id, retired_at: prefixes a register stopped using, so numbers already issued are never repeated |

### `identity`

| Table | Main columns |
| --- | --- |
| `users` | id, username, full_name, email, password_hash (Argon2id), pin_hash, status, locked_until, perm_version, is_service_account, must_change_password, version |
| `roles`, `role_permissions`, `user_roles` | Roles (system roles `admin`, `supervisor`, `cajero` and custom ones) with limits (max discount percent, max void amount); role to permission; user to role per branch or all branches |
| `permissions` | code, module, description, is_sensitive (reference data) |
| `auth_sessions` | id, user_id, family_id, terminal_id, branch_id, register_id, refresh_hash, expires_at, used_at, revoked_at |
| `override_tokens` | token_hash, permission, granted_by, granted_to, expires_at, used_at |
| `api_keys` | id, name, user_id (service account), key_prefix, secret_hash, scopes, expires_at, revoked_at |
| `login_attempts`, `pin_attempts` | Attempts used by the lockout policies |
| `security_settings` | min_length, lockout_threshold, lockout_window_minutes, lockout_duration_minutes, require2fa_for_admins |

### `catalog`

| Table | Main columns |
| --- | --- |
| `categories` | id, parent_id, name, code_prefix, tax_profile_id, status, version |
| `products` | id, category_id, name, brand, tax_profile_id, track_stock, sell_by, uom, allow_zero_price, allow_negative_stock, no_discount, status, version |
| `product_variants` | id, product_id, sku, price, cost, is_default, low_stock_threshold, status, version |
| `variant_barcodes` | id, variant_id, code, symbology |
| `modifier_groups`, `modifier_options`, `product_modifier_groups` | Modifier groups (name, min and max selection, status), their options (price delta, optional consumed variant and quantity) and the groups assigned to a product |
| `price_history` | variant_id, old_price, new_price, old_cost, new_cost, changed_by, changed_at |
| `tax_rates`, `tax_profiles`, `tax_profile_rates` | Rates (percent or fixed per unit, compound, validity period), profiles and the ordered rates of a profile |
| `import_jobs` | id, mode, status, row counters, file_asset_id, error_report_asset_id, claimed_at |
| `variant_sales_stats`, `variant_daily_sales`, `sku_sequences` | Units sold in the last 30 days (POS search ranking) and SKU counters per prefix |

### `inventory`

| Table | Main columns |
| --- | --- |
| `stock_levels` | branch_id, variant_id, on_hand, reserved, avg_cost, low_stock_threshold, version |
| `stock_reservations` | What a layaway holds of a variant (PAG-03): sale_id, variant_id, branch_id, quantity; deleted when it completes or is cancelled |
| `stock_movements` | id, branch_id, variant_id, type, quantity, unit_cost, balance_after, source_type, source_id, reason_code, offline_origin |
| `stock_adjustments`, `stock_adjustment_lines` | Adjustment document (number per branch, status, reason, reverses_id) and its lines |
| `stock_counts`, `stock_count_lines` | Physical count (number per branch, scope, status, uncounted policy) with the expected and counted quantity of each line; one OPEN or SUBMITTED count per branch |
| `stock_transfers`, `stock_transfer_lines` | Transfer between branches (global number, status, has_discrepancy) with quantity sent, unit cost, received and short per line |
| `stock_document_counters` | Row-locked counters of the count and transfer numbers |
| `stock_alerts`, `stock_discrepancies` | Low-stock alerts; shortages created by offline sales on tracked variants |
| `adjustment_reasons`, `inventory_settings` | Reason catalog; approval threshold |

### `cash`

| Table | Main columns |
| --- | --- |
| `payment_methods` | id, code, name, kind (`CASH`, `CARD`, `TRANSFER`, ...), requires_reference, opens_drawer, plugin_provider, branch_ids, status, version |
| `cash_sessions` | id, register_id, number, status, opened_by, holder_id (the cashier who sells in it; null while released), opening_float, suggested_float, counted_cash, float_left, expected_cash, cash_difference, difference_before_late_sync, closing_cash_method_id, closing_tolerance, closed_by, approved_by, version |
| `cash_session_entries` | id, session_id, type (sale payment, refund, vault drop, movement, customer credit payment), payment_method_id, amount, source_type, source_id |
| `cash_movements` | id, session_id, number, type, amount, reason_code, authorized_by, is_automatic, reverses_id |
| `cash_session_method_totals` | session_id, payment_method_id, expected_amount, counted_amount, difference |
| `register_cash_settings`, `cash_movement_reasons`, `cash_session_counters` | Per-register policy (shared session, tolerance, thresholds), reasons, counters |

### `customers`

| Table | Main columns |
| --- | --- |
| `customers` | id, type, full_name, document_type, document_number, phone_e164, email, marketing_opt_in, consent_at, is_system (Consumidor final), status (`ACTIVE`, `INACTIVE`, `ARCHIVED`: a duplicate merged into another customer), anonymized_at, search_text, version |
| `customer_credit_entries` | Append-only credit ledger (CLI-04): customer_id, type (`CHARGE`, `PAYMENT`, `REVERSAL`, `ADJUSTMENT`), amount, balance_after, sale_id, payment_method_id, cash_session_id, reference, note; `customers` also holds `credit_enabled` and `credit_limit` |
| `customer_loyalty_entries`, `loyalty_settings` | Append-only points ledger (CLI-03): customer_id, type (`EARN`, `REDEEM`, `REVERSAL`, `REFUND`, `ADJUSTMENT`), points (signed), balance_after, sale_id, reason; and the single-row program settings |
| `customer_stats`, `customer_product_stats` | Purchases, total spent, average ticket, last purchase; units per product (fed by events) |

### `purchasing`

| Table | Main columns |
| --- | --- |
| `suppliers`, `supplier_products` | Supplier (name, normalized tax id, code, payment terms, status) and the variants it sells (supplier SKU, last cost, preferred flag, one preferred supplier per variant) |
| `purchase_orders`, `purchase_order_lines` | Order (number `PO-`, supplier, branch, status, subtotal) and its lines (quantity ordered and received, unit cost) |
| `goods_receipts`, `goods_receipt_lines` | Receipt (number `GR-`, optional order, status, total, authorized_by) and its lines |
| `document_counters` | Row-locked counters of the order and receipt numbers |

### `sales`

| Table | Main columns |
| --- | --- |
| `sales` | id, branch_id, register_id, cash_session_id, cashier_id, customer_id, status, ticket_number, provisional_ticket_number, offline_origin, sync_applied, issued_at, late_sync, clock_skew_ms, catalog_snapshot_version, currency, subtotal, discount_total, tax_total, total, rounding_adjustment, paid_total, change_total, completed_at, voided_at, void_reason, authorized_by, parked_at, parked_by, parked_label, split_from_id, split_into, version |
| `sale_lines` | id, sale_id, line_no, parent_line_id, is_modifier, modifier_option_id, variant_id, sku and name snapshots, quantity, unit_price, unit_cost_snapshot, discount, net_amount, tax_amount, total, tax_profile_snapshot |
| `sale_line_taxes` | sale_line_id, tax_rate_id, sequence, name, rate, base, amount |
| `payments` | id, sale_id, cash_session_id, method_id, kind_snapshot, position, amount, tendered_amount, change_amount, reference, card_brand, last4, status |
| `printers`, `print_templates` | Printers per branch (connection, paper width, codepage) and receipt templates |
| `discount_reasons`, `void_reasons` | Reason catalogs (reference data) |

### `reporting`

| Table | Main columns |
| --- | --- |
| `sales_daily_facts`, `sales_void_facts` | Business-day facts per branch, register, cashier, variant and category: units, gross, discounts, net, tax, total, cost, counters |
| `payments_daily_facts`, `payments_void_facts` | What was collected per day and method, and the voided amounts |
| `export_jobs` | id, report, format, status, row_count, asset_id, expires_at (24 hours), claimed_at |

### `sync`

| Table | Main columns |
| --- | --- |
| `sync_operations` | op_id (primary key: the idempotency key of the push), terminal_id, type, document_id, status (`APPLIED`, `CONFLICT`, `REJECTED`), result (`jsonb`, what a repeat answers), client_created_at, received_at, sale_flagged (true when the push recorded the sale with `sync_applied`; the repair job looks for the false ones) |
| `sync_conflicts` | id, op_id, kind, entity_type, entity_id, terminal_id, user_id, client_version and server_version (`jsonb`), status (`OPEN`, `RESOLVED`), resolution, merge_target_id, note, resolved_by, resolved_at, `pii_redacted_at` (when the personal data of `client_version` was removed), version |
| `sync_id_aliases` | entity_type, client_id, server_id: the id a terminal generated for a customer that was merged into an existing one |
| `sync_settings` | The single row: `ticket_block_size`, `conflict_pii_retention_days` (90) |

### `integrations`

| Table | Main columns |
| --- | --- |
| `webhook_subscriptions` | id, url, description, event_types (`text[]`), secret_encrypted, previous_secret_encrypted, previous_secret_expires_at, status (`ACTIVE`, `DISABLED`, `SUSPENDED`), consecutive_failures, owner_plugin_id (null unless a plugin owns it), deleted_at |
| `webhook_deliveries` | id, subscription_id, event_id, event_type, entity_key, occurred_at, payload (`jsonb`), status (`PENDING`, `RETRYING`, `SUCCEEDED`, `DEAD`, `CANCELLED`), attempts, next_attempt_at, leased_until, last_response_code, last_error, completed_at; unique `(subscription_id, event_id)` while the delivery is not finished |
| `webhook_delivery_attempts` | id, delivery_id, attempt, started_at, response_code, response_ms, response_excerpt (first 1024 bytes), error |
| `plugins` | id (reverse-DNS text), version, status (`ACTIVE`, `DISABLED`, `ERROR`, `UNINSTALLED`), manifest (`jsonb`), manifest_signature, source_id, base_url, settings_encrypted, secret_encrypted, service_user_id, api_key_id, subscription_id, consecutive_hook_timeouts, installed_at, installed_by |
| `plugin_registry_sources` | id, name, url, trusted_keys (`text[]`, ECDSA P-256 public keys in PEM), enabled |

Secrets (webhook signing secrets, plugin settings) are stored encrypted with AES-256-GCM under `Integrations:SecretsKey`, which never lives in the database.

## API

All routes live under `/api/v1`. The OpenAPI 3.1 document is served at `/api/v1/openapi.json` and the Scalar UI at `/docs`.
A permission shown as `(auth)` only requires a signed-in caller, `(public)` needs no authentication, and `(handler)` marks a permission
checked inside the handler (a supervisor `X-Override-Token` can stand in for the sensitive ones). Endpoints marked `If-Match`
need the current `ETag`, endpoints marked `Idempotency-Key` accept the header.

### Setup and organization

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET | `/setup/status` | public | Whether the first-run wizard was completed |
| GET | `/setup/currencies` | public | ISO 4217 currencies the wizard offers |
| POST | `/setup` | public | Creates business, administrator, main branch, register and default terminal in one transaction |
| GET | `/settings/business` | `settings.business.read` | Business settings (ETag = version) |
| PATCH | `/settings/business` | `settings.business.update` | Partial update, `If-Match` |
| PUT | `/settings/business/logo` | `settings.business.update` | Logo upload (PNG, JPG or SVG up to 1 MB) |
| GET | `/currencies`, `/currencies/{code}/denominations` | (auth) | Currencies and their bills and coins |
| GET | `/branches`, `/branches/{id}` | `settings.branches.manage` | Branches (`status` filter) |
| POST, PATCH | `/branches`, `/branches/{id}` | `settings.branches.manage` | Creates or updates a branch (the code is immutable), `If-Match` on PATCH |
| POST | `/branches/{id}/deactivate`, `/activate`, `/make-main` | `settings.branches.manage` | Branch actions, `If-Match`; the main branch or one with active registers cannot be deactivated |
| GET | `/registers`, `/registers/{id}` | `settings.branches.manage` | Registers (`branch_id` and `status` filters) |
| POST, PATCH | `/registers`, `/registers/{id}` | `settings.branches.manage` | Creates or updates a register; `next_ticket_number` only goes up; `If-Match` on PATCH |
| POST | `/registers/{id}/deactivate`, `/activate` | `settings.branches.manage` | Deactivation revokes the terminals and needs no open cash session; `If-Match` |
| POST | `/registers/{id}/pairing-codes` | `settings.branches.manage` | 8-character pairing code valid 10 minutes |
| GET, PATCH | `/terminals`, `/terminals/{id}` | `settings.branches.manage` | Terminals; PATCH renames, `If-Match` |
| POST | `/terminals/pair` | public | Exchanges a pairing code for a terminal; the device token is shown once |
| POST | `/terminals/{id}/revoke` | `settings.branches.manage` | Revokes the device token and the sessions of the terminal |
| POST | `/terminals/current/heartbeat` | public (`X-Device-Token`) | Terminal liveness; optional `client_time`, `pending_operations` and `oldest_pending_at` feed the clock skew and the sync status (see [Offline and sync](#offline-and-sync)) |

### Identity and security

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| POST | `/auth/login` | public | Username and password; `X-Device-Token` optional (makes it a terminal session) |
| POST | `/auth/pin-login` | public (`X-Device-Token`) | PIN sign-in on a paired terminal |
| POST | `/auth/refresh` | public | Rotates the refresh token (reuse revokes the session family) |
| POST | `/auth/logout` | (auth) | Revokes the current session |
| POST | `/auth/override` | (auth) | A supervisor authorizes one sensitive permission with their PIN; single-use token valid 60 seconds |
| GET | `/terminals/current/cashiers` | public (`X-Device-Token`) | Cashiers of the terminal's branch (name and avatar) |
| GET, POST | `/users` | `users.read`, `users.create` | List and create users (service accounts included) |
| GET, PATCH | `/users/{id}` | `users.read`, `users.update` | One user; update with `If-Match` |
| POST | `/users/{id}/disable`, `/enable`, `/reset-password`, `/reset-pin`, `/unlock` | `users.update` | Account administration |
| PUT | `/users/{id}/roles` | `users.update` | Replaces the roles (per branch), `If-Match` |
| GET, POST | `/roles` | `roles.read`, `roles.manage` | Roles |
| GET, PATCH, DELETE | `/roles/{id}` | `roles.read`, `roles.manage` | One role; update with `If-Match`; system roles are immutable |
| GET | `/permissions` | `roles.read` | Permission catalog |
| GET | `/me/permissions` | (auth) | Effective permissions and limits, optionally per `branch_id` |
| POST | `/me/password` | (auth) | Changes the own password |
| GET, PUT | `/settings/security` | `settings.security.manage` | Password length and lockout policy, `If-Match` on PUT |
| GET, POST | `/api-keys` | `integrations.api_keys.manage` | List and create keys (the secret is shown once) |
| GET, PATCH | `/api-keys/{id}` | `integrations.api_keys.manage` | One key; update with `If-Match` |
| POST | `/api-keys/{id}/revoke` | `integrations.api_keys.manage` | Revokes a key |

### Catalog

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET, POST | `/categories` | `catalog.read`, `catalog.categories.manage` | Category tree |
| PATCH, DELETE | `/categories/{id}` | `catalog.categories.manage` | Update (`If-Match`) and delete |
| GET, POST | `/products` | `catalog.read`, `catalog.products.create` | Products with their variants and barcodes |
| GET | `/products/{id}` | `catalog.read` | One product: `variant` is the default variant, `options` the option axes with their value ids, `variants` every non-deleted variant with its `option_values` |
| GET, POST | `/modifier-groups` | `catalog.read`, `catalog.products.update` | Modifier groups with their options (`price_delta`, optional `consumes_variant_id` and `consumes_quantity`) and `min_select`/`max_select`; `MODIFIER_CONSUMPTION_INVALID` |
| GET, PATCH | `/modifier-groups/{id}` | `catalog.read`, `catalog.products.update` | PATCH updates name, range and options (with `id` updates, without `id` creates, absent ones are archived), `If-Match` |
| POST | `/modifier-groups/{id}/archive`, `/restore` | `catalog.products.update` | Archived groups leave the products and the POS |
| PUT | `/products/{id}/modifier-groups` | `catalog.products.update` | Replaces the ordered groups of a product (up to 10; `MODIFIER_GROUP_INACTIVE`), `If-Match` |
| PUT | `/products/{id}/options` | `catalog.products.update` | Replaces the option axes (0 to 3, each with 1 to 50 values), product `If-Match`; the axes are fixed once defined (`OPTIONS_LOCKED`), a value used by a variant stays (`OPTION_VALUE_IN_USE`) |
| POST | `/products/{id}/variants` | `catalog.products.create` | Adds a variant with `option_values` by axis name (`{"Talla":"M","Color":"Rojo"}`), `sku?`, `price`, `cost`, `barcodes?`, `low_stock_threshold?`; `201` with the variant and `ETag` of the variant. `VARIANT_COMBINATION_TAKEN`, `PRODUCT_HAS_NO_OPTIONS`, `VARIANT_LIMIT_EXCEEDED` (100) |
| POST | `/products/{id}/variants/generate` | `catalog.products.create` | `{ "price", "cost" }`: creates the combinations that are missing and returns the product |
| PATCH | `/products/{id}` | `catalog.products.update` | Update, `If-Match` |
| POST, DELETE | `/products/{id}/archive`, `/restore`, `/products/{id}` | `catalog.products.update` | Archive, restore, delete |
| PATCH | `/variants/{id}` | `catalog.products.update` | Updates `sku`, `low_stock_threshold`, `barcodes` and `option_values` (re-combination), `If-Match` of the variant; price, cost and the derived `name_suffix` are not accepted |
| POST | `/variants/{id}/archive`, `/restore`, `/make-default` | `catalog.products.update` | Archived variants leave the POS search and cannot be sold (`VARIANT_INACTIVE`); the default variant (`VARIANT_IS_DEFAULT`) and the last active one (`LAST_ACTIVE_VARIANT`) cannot be archived; the new default must be active |
| PUT | `/variants/{id}/price` | `catalog.prices.update` | Changes price and cost, `If-Match` |
| GET | `/variants/{id}/price-history` | `catalog.read` | Price history |
| GET, POST | `/tax-rates`, `/tax-profiles` | `settings.taxes.manage` | Tax rates and profiles |
| GET, PATCH, DELETE | `/tax-rates/{id}`, `/tax-profiles/{id}` | `settings.taxes.manage` | One rate or profile; PATCH needs `If-Match` |
| POST | `/tax-profiles/import-template` | `settings.taxes.manage` | Creates the profiles of a country template |
| GET | `/products/{id}/effective-tax` | `catalog.read` | The profile and rates that apply to a product today |
| POST | `/imports/products` | `catalog.import` | Uploads a products CSV (multipart); `202` with a job |
| GET | `/imports/templates/products.csv` | `catalog.import` | CSV template |
| GET | `/imports/{id}`, `/imports/{id}/errors.csv` | `catalog.import` | Job state and error report |
| GET | `/imports/{id}/rows` | `catalog.import` | Validation result row by row (`status` VALID, ERROR or WARNING, `cursor`, `limit`); removed once the job is applied |
| POST | `/imports/{id}/apply` | `catalog.import` | Applies a validated job in the background |
| GET | `/exports/products.csv` | `catalog.export` | Catalog export, one row per variant; the `options` column carries `Talla=M;Color=Rojo` and the import rejects rows where it is not empty (`OPTIONS_NOT_SUPPORTED`) |
| GET | `/pos/lookup` | `pos.catalog.read` | Resolves a scanned code (barcode, SKU or scale barcode) |
| GET | `/pos/search` | `pos.catalog.read` | Text search for the POS (variants carry `option_values`; archived variants are not listed) |
| GET | `/pos/catalog-snapshot` | `pos.catalog.read` | Changes since an opaque cursor, for offline caches |

Product options and variants (CAT-02): the product is the concurrency root of its variants. Defining options gives the default variant the first value of
every axis; each variant has exactly one value per axis, the combination is unique among non-deleted variants, and its `name_suffix` is derived from the
values (`M / Rojo`). Creating, generating, re-combining, archiving or choosing the default variant locks the product row and bumps its version (`ETag` of
`GET /products/{id}`); `PUT /variants/{id}/price` keeps its own `If-Match`. Variants expose `option_values` as
`[{ "option_id", "option", "value_id", "value" }]` in axis order. The catalog migration is `ProductOptionsAndVariantAttributes` (tables
`product_options`, `product_option_values`, `variant_option_values`).

### Inventory

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET | `/stock` | `inventory.read` | Stock levels |
| GET | `/stock/reorder-suggestions` | `inventory.read` | Variants below their threshold |
| GET | `/stock/{variantId}/movements` | `inventory.read` | Ledger of a variant |
| PATCH | `/stock/{variantId}/threshold` | `inventory.settings.update` | Low-stock threshold, `If-Match` |
| GET, POST | `/stock-adjustments` | `inventory.read`, `inventory.adjust` | Adjustments; above the approval threshold `inventory.adjust.approve` (handler), `Idempotency-Key` |
| GET | `/stock-adjustments/{id}` | `inventory.read` | One adjustment |
| POST | `/stock-adjustments/{id}/post`, `/reverse` | `inventory.adjust` | Posts a draft (approval by `inventory.adjust.approve`) or reverses it, `Idempotency-Key` |
| GET | `/adjustment-reasons` | `inventory.read` | Reason catalog |
| POST | `/imports/initial-stock` | `inventory.adjust` | Initial stock from CSV, `Idempotency-Key` |
| GET, POST | `/stock-discrepancies`, `/stock-discrepancies/{id}/resolve` | `inventory.read`, `inventory.adjust` | Shortages from offline sales |
| GET, POST | `/stock-alerts`, `/stock-alerts/{id}/dismiss` | `inventory.read` | Low-stock alerts |
| GET, PUT | `/settings/inventory` | `inventory.read`, `inventory.settings.update` | Approval threshold, `If-Match` on PUT |
| GET, POST | `/stock-counts`, `/stock-counts/{id}` | `inventory.read`, `inventory.adjust` | Physical counts (FULL or PARTIAL); blind while OPEN unless `inventory.count.approve` |
| PUT | `/stock-counts/{id}/lines` | `inventory.adjust` | Records counted quantities, SET or ADD, up to 500 items |
| POST | `/stock-counts/{id}/submit`, `/reopen`, `/cancel` | `inventory.adjust` | Count transitions, optional `If-Match` |
| POST | `/stock-counts/{id}/post` | `inventory.adjust` + `inventory.count.approve` (handler) | One `COUNT_ADJUST` per difference, atomically; `Idempotency-Key` |
| GET, POST | `/stock-transfers`, `/stock-transfers/{id}` | `inventory.read`, `inventory.transfer.dispatch` | Transfers between branches (`branch_id`, `direction`, `status` filters) |
| PUT | `/stock-transfers/{id}/lines` | `inventory.transfer.dispatch` | Replaces the lines of a DRAFT, `If-Match` |
| POST | `/stock-transfers/{id}/dispatch`, `/cancel` | `inventory.transfer.dispatch` | Dispatch writes `TRANSFER_OUT` at the origin average cost; `Idempotency-Key` on dispatch |
| POST | `/stock-transfers/{id}/receive` | `inventory.transfer.receive` | Single receipt, writes `TRANSFER_IN` at the dispatch cost, shortfalls flagged; `Idempotency-Key` |

### Purchasing

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET, POST | `/suppliers` | `purchasing.suppliers.read`, `purchasing.suppliers.manage` | Suppliers (`q`, `status`); duplicate tax id or code is `SUPPLIER_DUPLICATE` |
| GET, PATCH, DELETE | `/suppliers/{id}` | `purchasing.suppliers.read`, `purchasing.suppliers.manage` | One supplier; PATCH `If-Match` (`status` deactivates); DELETE only without documents |
| GET, PUT | `/suppliers/{id}/products` | `purchasing.suppliers.read`, `purchasing.suppliers.manage` | Variants the supplier sells, last cost and preferred flag |
| GET, POST | `/purchase-orders`, `/purchase-orders/{id}` | `purchasing.suppliers.read`, `purchasing.orders.manage` | Purchase orders (`supplier_id`, `branch_id`, `status`) |
| PATCH, PUT | `/purchase-orders/{id}`, `/purchase-orders/{id}/lines` | `purchasing.orders.manage` | Header and lines of a DRAFT, `If-Match` |
| POST | `/purchase-orders/{id}/approve` | `purchasing.orders.approve` | Approves a DRAFT |
| POST | `/purchase-orders/{id}/cancel`, `/close` | `purchasing.orders.manage` | Cancels an order without receipts, or closes what is pending |
| GET, POST | `/goods-receipts`, `/goods-receipts/{id}` | `purchasing.suppliers.read`, `purchasing.receipts.create` | Receipts against an order, or direct with `purchasing.receipts.direct` |
| PUT | `/goods-receipts/{id}/lines` | `purchasing.receipts.create` | Replaces the lines of a DRAFT, `If-Match` |
| POST | `/goods-receipts/{id}/post` | `purchasing.receipts.post` + `purchasing.receipts.over_receive` (handler) | Enters the stock, updates the order and the supplier cost in one transaction; `Idempotency-Key` |
| POST | `/goods-receipts/{id}/cancel` | `purchasing.receipts.create` | Cancels a DRAFT |

### Cash

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET | `/payment-methods` | (auth) | Payment methods |
| GET, POST | `/payment-methods`, `/payment-methods/{id}` | `settings.payments.manage` | One method; create |
| PATCH, DELETE | `/payment-methods/{id}` | `settings.payments.manage` | Update (`If-Match`) and delete |
| GET, PUT | `/registers/{id}/cash-settings` | `settings.branches.manage` | Per-register cash policy, `If-Match` on PUT |
| POST | `/cash-sessions` | `cash.session.open` | Opens the session of a register, `Idempotency-Key` |
| GET | `/cash-sessions/{id}`, `/registers/{id}/current-session` | `cash.session.read_own` | A session and the current one of a register, with `register_name`, `holder_id` and `holder_name` |
| POST | `/registers/{id}/current-session/release` | `cash.session.read_own` | Frees the OPEN session from its cashier without closing it; needs `cash.session.release` or `X-Override-Token` (handler); `SESSION_NOT_OPEN`, `SESSION_ALREADY_RELEASED` |
| POST | `/cash-sessions/{id}/claim` | `cash.session.open` | The caller takes a released session of its register and sells in it; `SESSION_NOT_OPEN`, `SESSION_NOT_RELEASED` |
| POST | `/cash-sessions/{id}/start-closing`, `/declare`, `/close`, `/cancel-closing` | `cash.session.close` | Closing flow; `close` out of tolerance needs `cash.difference.approve` (handler) |
| GET | `/cash-sessions/{id}/z-report` | `cash.session.read_own` | Z report of a closed session (JSON, or PDF with `Accept: application/pdf`) |
| GET, POST | `/cash-sessions/{id}/movements` | `cash.session.read_own`, `cash.movement.create` | Cash in and out; above the threshold `cash.movement.approve`, `Idempotency-Key` |
| POST | `/cash-movements/{id}/reverse` | `cash.movement.create` | Reverses a movement, `Idempotency-Key` |
| GET | `/reports/cash-differences`, `/reports/cash-differences/by-cashier` | (handler) | `reports.cash.read` or `cash.session.read_own`; export needs `reports.export` |

### Customers

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET | `/customers/search` | `customers.read` | Accent-insensitive search by name, document, phone or e-mail |
| GET | `/customers` | `customers.read` | Customers by name with `credit_enabled`, `credit_limit` and `balance`; `with_balance=true` keeps those that owe; `q`, cursor pagination |
| PUT | `/customers/{id}/credit` | `customers.credit.manage` | Enables credit and sets the limit (audited with the previous value), `If-Match`; `CREDIT_NOT_ALLOWED` for Consumidor final and anonymized customers |
| POST | `/customers/{id}/credit/adjustments` | `customers.credit.manage` | Positive or negative correction of the balance with a mandatory reason (audited) |
| POST | `/customers/{id}/credit/payments` | `customers.credit.payment` | Payment ("abono") received in the caller's open cash session; `CREDIT_OVERPAYMENT` above the balance; `Idempotency-Key` |
| GET | `/customers/{id}/credit`, `/{id}/credit/payments/{payment_id}/receipt` | `customers.read` | `{ enabled, limit, balance, available, entries[], next_cursor }` (newest first) and the printable proof of a payment |
| POST | `/customers` | `customers.create` | Creates a customer (`CUSTOMER_DUPLICATE` carries `existing_id`) |
| GET | `/customers/{id}`, `/{id}/stats`, `/{id}/export` | `customers.read` | Customer, statistics and the data held (habeas data) |
| GET | `/customers/{id}/sales` | `customers.read` | Purchase history; lines need `customers.history.read` |
| PATCH | `/customers/{id}` | `customers.update` | Update, `If-Match` |
| POST | `/customers/{id}/anonymize` | `customers.delete` | Erases personal data, keeps the id and the sales |

### Sales

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| POST | `/sales` | `sales.create` | Creates a DRAFT in the open cash session of the terminal's register, `Idempotency-Key` |
| GET | `/sales` | `sales.create` | Search by ticket, dates, total, customer, payment reference or card last four (`reference_last4`), register and status (`PARKED` lists the parked sales) |
| GET | `/sales/{id}` | `sales.create` | Sale with lines, taxes and totals (ETag = version) |
| POST | `/sales/{id}/customer`, `/discard` | `sales.create` | Assigns the customer or discards a DRAFT, `If-Match` |
| POST | `/sales/{id}/park`, `/resume` | `sales.create` | Parks a DRAFT (at most 20 per register) or resumes it from the same register, `If-Match` |
| POST | `/sales/{id}/split` | `sales.create` | Splits a DRAFT into 2 to 10 child DRAFT sales, `If-Match`, `Idempotency-Key` |
| POST, PATCH, DELETE | `/sales/{id}/lines`, `/lines/{lineId}` | `sales.create` | Add (with `modifiers: [option_id]`, `MODIFIERS_INVALID`; each option is a sub-line that follows the parent, `LINE_IS_MODIFIER` when changed directly), change quantity or price, remove; `sales.price.override` and `sales.line.remove_after_print` (handler), `If-Match` |
| PUT, DELETE | `/sales/{id}/lines/{lineId}/discount`, `/sales/{id}/discount` | `sales.discount.apply` | Line and document discount; above the role limit `sales.discount.apply_above_limit` (handler), `If-Match` |
| GET | `/discount-reasons` | `sales.discount.apply` | Discount reasons |
| POST | `/pricing/preview` | `pos.catalog.read` | Runs the totals engine without persisting anything |
| POST | `/sales/{id}/complete` | `sales.create` | Checkout: payments, stock, ticket, cash ledger; `STORE_CREDIT` payments charge the customer account under a row lock (`CUSTOMER_REQUIRED`, `CREDIT_NOT_ALLOWED`, `CREDIT_LIMIT_EXCEEDED` with `available`); a void reverses the charge; `If-Match`, `Idempotency-Key` |
| POST | `/sales/{id}/layaway` | `sales.create` | Starts a layaway (PAG-03): deposit of at least `layaway_min_deposit_percent` (`DEPOSIT_TOO_LOW`), customer required (`CUSTOMER_REQUIRED`), no `STORE_CREDIT` (`METHOD_NOT_ALLOWED`), reserves the stock (`INSUFFICIENT_STOCK`); `If-Match`, `Idempotency-Key` |
| POST | `/sales/{id}/payments` | `sales.create` | Installment on a PARTIALLY_PAID sale in the caller's open session; completes the sale when the balance is paid; `SALE_NOT_PARTIALLY_PAID`; `If-Match`, `Idempotency-Key` |
| POST | `/sales/{id}/cancel-layaway` | `sales.layaway.cancel` | Cancels a layaway (audited), releases the stock and refunds in cash or as customer credit (`refund_method_id`); `If-Match`, `Idempotency-Key` |
| GET, PATCH | `/settings/sales` | `settings.payments.manage` (GET also with `sales.create`) | `layaway_min_deposit_percent` (default 20) and `layaway_days` (default 30); audited |
| GET, PATCH | `/settings/loyalty` | `marketing.coupons.manage` | Loyalty program (CLI-03): `enabled`, `amount_per_point`, `point_value`, `min_points_to_redeem`; audited |
| GET | `/customers/{id}/loyalty` | `customers.read` | Points balance and ledger, newest first, cursor pagination |
| POST | `/customers/{id}/loyalty/adjustments` | `customers.credit.manage` | Positive or negative points correction with a reason (audited) |
| PUT, DELETE | `/sales/{id}/loyalty`, `/sales/{id}/coupon` | `sales.discount.apply` | Redeems points or applies a coupon as the document discount (`INSUFFICIENT_POINTS`, `COUPON_INVALID` with `reason`, `DOCUMENT_DISCOUNT_TAKEN`, `LOYALTY_DISABLED`); `If-Match` |
| GET, POST, GET, PATCH, DELETE | `/coupons`, `/coupons/{id}` | `marketing.coupons.manage` | Coupon CRUD (PERCENT or AMOUNT, dates, `min_purchase`, `max_uses`, `max_uses_per_customer`); `PATCH` with `If-Match`, `DELETE` only while unused |
| POST | `/sales/{id}/void` | `sales.create` + `sales.void` (handler) | Voids a COMPLETED sale; `sales.void.closed_session` for a closed session, `Idempotency-Key` |
| GET | `/sales/{id}/receipt` | `sales.create` | Receipt as JSON, or `format=text` or `escpos` for a printer; modifier sub-lines print under their parent with `+` and the amount when it is above zero |
| POST | `/sales/{id}/reprint` | `sales.create` + `sales.receipt.reprint` (handler) | Receipt copy; the last sale of the open session is free |
| POST | `/sales/{id}/print-status` | `sales.create` | The client reports `PRINTED` or `FAILED` |
| GET | `/void-reasons` | (auth) | Void reasons |
| GET, POST, PATCH, DELETE | `/printers`, `/print-templates` (and `/{id}`) | (auth) to read, `settings.printing.manage` to change | Printers and print templates; PATCH needs `If-Match` |
| POST | `/print-templates/{id}/preview` | `settings.printing.manage` | Renders a template with a sample sale |

### Reporting, audit and system

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET | `/reports/sales` | `reports.sales.read` | Sales by day, week, month, branch, register, cashier, category or variant (at most 2 dimensions); `branch_id` may be repeated or `all`; the answer has `incomplete`; `format=csv` or `pdf` needs `reports.export` |
| GET | `/reports/payments` | `reports.sales.read` | What was collected, net of voided sales |
| GET | `/reports/margin` | `reports.margin.read` | Net sales, cost, gross margin and `margin_pct` by the dimensions of the sales report (default `category`); every request is audited; lines without a cost snapshot count cost 0; `format=csv` or `pdf` needs `reports.export` |
| GET | `/reports/inventory-valuation` | `reports.inventory.read` | What the stock is worth now (on hand x average cost, catalog cost when there is none; negative stock valued 0) by `variant`, `category` or `branch`, with `branch_id`, `category_id` and `include_zero`; `format=csv` or `pdf` needs `reports.export` |
| GET | `/dashboard` | `reports.dashboard.read` | KPIs of today, 7 days, 30 days or the month (also `sync_conflicts_overdue`); margin needs `reports.margin.read`; `branch_id` may be repeated or `all` |
| GET | `/branches/sync-status` | `reports.sales.read` | How up to date each branch in the caller's scope is: `last_sync_at`, `pending_operations`, `oldest_pending_at` and its terminals |
| GET | `/exports/{jobId}`, `/exports/{jobId}/download` | `reports.export`, `audit.export` or `system.data.export_all` | State and file of an asynchronous export (24 hours) |
| GET | `/audit`, `/audit/verify`, `/audit/archives` | `audit.read` | Audit trail, hash-chain verification, archived months |
| GET | `/audit/export`, `/audit/archives/{archiveId}/download` | `audit.export` | CSV or PDF export (more than 10,000 rows: `202` with a job) and archive download |
| GET | `/assets/{id}` | (auth) | Image bytes of the logo or a product picture |
| GET, POST | `/backups` | `system.backups.manage` | List and take a backup |
| GET | `/backups/{backupId}/download` | `system.backups.manage` | Encrypted backup file |
| POST | `/backups/{backupId}/restore` | `system.backups.manage` | Restore (see [Backups](#backups-restore-and-full-export)) |
| GET, PUT | `/settings/backups` | `system.backups.manage` | Schedule and retention, `If-Match` on PUT |
| GET | `/system/version` | (public) | Product version, commit and API version |
| POST | `/system/export-all` | `system.data.export_all` | Queues the full data export; `202` with a job |

### Integrations

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET, POST | `/webhooks` | `integrations.webhooks.manage` | List (cursor pagination, never the secret) and create a subscription; `201` returns the `secret` once. `WEBHOOK_URL_INVALID`, `UNKNOWN_EVENT_TYPE` (422), `SECRETS_KEY_NOT_CONFIGURED` (503); at most 50 subscriptions |
| GET, PATCH, DELETE | `/webhooks/{id}` | `integrations.webhooks.manage` | One subscription; PATCH `If-Match` (`url`, `description`, `event_types`, `status` `ACTIVE` or `DISABLED`; `ACTIVE` reactivates a suspended one); DELETE is logical. A plugin's own subscription answers `409 PLUGIN_OWNED` |
| POST | `/webhooks/{id}/rotate-secret` | `integrations.webhooks.manage` | New secret, shown once; the old one keeps signing for 24 hours |
| POST | `/webhooks/{id}/test` | `integrations.webhooks.manage` | Queues a synthetic `ping` for that subscription only (`202` with the delivery); `409 WEBHOOK_NOT_ACTIVE` when disabled or suspended |
| GET | `/webhooks/{id}/deliveries` | `integrations.webhooks.manage` | Deliveries with their attempts (`status`, `event_type`), newest first |
| POST | `/webhook-deliveries/{id}/redeliver` | `integrations.webhooks.manage` | New delivery of the same event (same `X-POS-Event-Id`) for a `DEAD` or `SUCCEEDED` one; `409 DELIVERY_IN_PROGRESS` |
| GET | `/events/types` | `integrations.webhooks.manage` | Catalog of event types with their `schema_version`, plus `ping` |
| GET | `/plugins/registry` | `plugins.manage` | Versions offered by the enabled registry sources (`q`), with `installed_version` and compatibility |
| GET, POST | `/plugins/registry-sources` | `plugins.manage` | Registry sources (index URL and trusted public keys) |
| GET, DELETE | `/plugins/registry-sources/{id}` | `plugins.manage` | One source; it cannot be deleted while an installed plugin comes from it |
| GET | `/plugins`, `/plugins/{id}` | `plugins.manage` | Installed plugins with manifest, status and `ui_extensions` |
| POST | `/plugins` | `plugins.manage` | Installs `{ id, version, source_id, base_url, approved_permissions }`; `201` returns `api_key` and `signing_secret` once |
| POST | `/plugins/{id}/enable`, `/disable`, `/upgrade`, `/ping` | `plugins.manage` | Lifecycle; upgrade takes `{ version, approved_permissions }`; ping calls the `Diagnostics.ping` hook (3 s limit) |
| DELETE | `/plugins/{id}?purge=false` | `plugins.manage` | Uninstalls; `purge=true` also drops the settings and the record |
| GET, PUT | `/plugins/{id}/settings` | `plugins.manage` | Settings validated against the manifest's `settings_schema`; PUT `If-Match`; `x-secret` fields come back as `null` with `<field>_set: true` |

### Offline and sync

| Method | Route | Permission | Description |
| --- | --- | --- | --- |
| GET | `/health` | public | `{ status, server_time }` without touching the database; not rate limited and reachable in maintenance mode. The terminal uses it to detect the outage |
| GET, PATCH | `/settings/sync` | `settings.branches.manage` | `ticket_block_size` (default 200, 10 to 10,000) and `conflict_pii_retention_days` (default 90, 7 to 3,650: how long a resolved duplicate-customer conflict keeps the personal data it copied), `If-Match` on PATCH; audited |
| POST | `/terminals/current/ticket-blocks` | public (`X-Device-Token`) | Reserves a block of consecutive ticket numbers of the terminal's register; `409 TICKET_BLOCK_LIMIT` with two blocks not used up |
| GET | `/terminals/current/offline-bundle` | public (`X-Device-Token`) | The signed offline bundle (24 hours); `503 SYNC_SIGNING_KEY_NOT_CONFIGURED` |
| GET | `/sync/bundle-key` | public | The public key (PEM), its `key_id` and the algorithm, for the terminal to pin when it is paired |
| POST | `/sync/push` | public (`X-Device-Token`) | The offline queue: 1 to 100 operations, idempotent by `op_id` |
| GET | `/sync/pull` | public (`X-Device-Token`) | What changed on the server since an opaque cursor |
| GET | `/sync/conflicts`, `/sync/conflicts/{id}` | `sync.conflicts.resolve` | The inbox (`status`, `kind`, `terminal_id`, cursor pagination; `overdue`) and one conflict with the ETag |
| POST | `/sync/conflicts/{id}/resolve` | `sync.conflicts.resolve` | Resolves a conflict (audited), `If-Match` |

### Conventions

**Format.** JSON bodies and parameters are `snake_case` and enums are `UPPER_SNAKE`. Money and quantities are **strings** with fixed
decimals (money 4, quantity 3) so no client rounds them, and a document that holds money carries its `currency` (ISO 4217):

```json
{ "id": "0198...", "status": "COMPLETED", "currency": "COP", "total": "11900.0000", "lines": [ { "quantity": "2.000", "unit_price": "5000.0000" } ] }
```

**Errors.** Every failure is [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) Problem Details (`application/problem+json`) with a stable
`code`, optional `errors[]` per field and the `request_id`. The `title` is localized to Spanish (default) or English according
to `Accept-Language` (the example is the English one); the `code` never changes:

```json
{
  "type": "https://openpos.dev/errors/insufficient-stock",
  "title": "Insufficient stock",
  "status": 409,
  "detail": "BEB-0001: requested 3, available 2",
  "instance": "/api/v1/sales/0198.../complete",
  "code": "INSUFFICIENT_STOCK",
  "request_id": "0198a3f6c1d27b9e8f4a5c6d7e8f9a0b"
}
```

Validation failures use `VALIDATION_FAILED` (`400`) with `errors: [ { "field": "payments[0].amount", "code": "invalid_amount", "message": "..." } ]`.
The HTTP status follows the error type: `400` bad request, `401` unauthenticated, `403` forbidden or over a limit, `404` not found,
`409` conflict with the current state, `410` gone, `412` version mismatch, `413` payload too large, `422` business validation,
`423` locked (`SETUP_REQUIRED`, `ACCOUNT_LOCKED`), `428` precondition required, `429` rate limited, `503` maintenance or unavailable,
`500` unexpected. The code catalog is `ErrorCodes` in the SharedKernel and every code has a Spanish and an English title.

**Optimistic concurrency.** Resources that change return an `ETag` with their `version`. Writes that depend on the current state
require `If-Match: "<version>"`: a missing header is `428 PRECONDITION_REQUIRED`, a stale one `412 VERSION_MISMATCH`.

### Idempotency

Commands that can be retried (checkout, void, open cash session, create sale, stock adjustments, cash movements) accept an
`Idempotency-Key` header with a UUID. The key and a hash of the canonical request body are stored, together with the response, in the same
transaction as the command, serialized per key with an advisory lock. The same key with the same body **replays the stored response**
without running the command again; the same key with a different body answers `409 IDEMPOTENCY_CONFLICT`. Failed requests are not
stored, so they can be retried with the same key. Without the header the command is not deduplicated.

**Other conventions**

* **Pagination**: lists use cursors, `?limit=` (default 50, at most 200) and `?cursor=`, and answer `{ "data": [...], "next_cursor": "..." }`
  (`null` on the last page).
* **Sorting**: paginated lists accept `?sort=` with up to two comma-separated fields, `-` for descending (`?sort=-total,ticket_number`); `id`
  (or the list's unique key) is always the last tie-breaker, so paging never repeats or skips a row. The allowed fields are in the description of the
  `sort` parameter in the OpenAPI document: `/products` (`name`, `sku`, `price`, `created_at`, `updated_at`; default `name`), `/sales` and
  `/customers/{id}/sales` (`completed_at`, `total`, `ticket_number`; default `-completed_at`), `/stock` (`on_hand`, `updated_at`, `variant_id`; default
  `variant_id`), `/stock/{variantId}/movements` (`created_at`; default `-created_at`), `/stock-adjustments` (`created_at`, `number`; default `-number`),
  `/stock-alerts` (`triggered_at`), `/stock-discrepancies` (`created_at`), `/users` (`username`, `full_name`, `created_at`; default `username`),
  `/audit` (`seq`, `created_at`; default `-seq`) and `/backups` (`started_at`; default `-started_at`). An unknown or repeated field is
  `400 VALIDATION_FAILED` with field `sort` and code `invalid_sort`. A cursor is only valid for the sort that issued it: a malformed cursor, or one
  used with another sort, is `400 VALIDATION_FAILED` with field `cursor` and code `invalid_cursor` on every paginated list.
* **`X-Request-Id`**: accepted when it is 1 to 64 letters, digits, `-`, `_` or `.`; otherwise generated. Always returned and written in the logs and the audit trail.
* **Rate limits**: public endpoints 120 requests per minute per IP and API keys 600 per minute per key (`RateLimiting:*`). Every limited response
  carries `RateLimit-Limit`, `RateLimit-Remaining` and `RateLimit-Reset`; a rejected request is `429 RATE_LIMITED` with `Retry-After`. The counters live
  in PostgreSQL by default (`RateLimiting__Store=Postgres`), so several API replicas share one limit; if the database cannot be reached the request is
  let through and a warning is logged. The worker purges counters older than an hour.
  Failed sign-ins also lock accounts, PINs per terminal and IPs (`ACCOUNT_LOCKED`, `PIN_LOCKED_ON_TERMINAL`).
* **Supervisor override**: a cashier asks `POST /auth/override` for a single-use token (60 seconds) for one sensitive permission and sends it as
  `X-Override-Token` on the protected call (for example a discount above the role limit or a void). The use is audited with the supervisor as `authorized_by`.
* **First-run gate**: until `POST /setup` succeeds every endpoint except `/api/v1/setup*`, `/api/v1/auth*`, `/health*`, `/docs*` and the OpenAPI
  document answers `423 SETUP_REQUIRED`.
* **Authentication**: (1) `Authorization: Bearer <JWT>` access token (HS256, 15 minutes by default) obtained with `/auth/login` or `/auth/pin-login`,
  renewed with the rotating refresh token (12 hours for terminal sessions, 7 days otherwise); the token holds the user, branch, terminal and
  register while the permissions are resolved from the database on every request; (2) `X-Device-Token`, the secret of a paired terminal,
  required by `/auth/pin-login` and the terminal endpoints that are not behind a user session; (3) API keys `Authorization: Bearer pos_sk_<id>_<secret>`
  that belong to a service account and get its permissions (optionally narrowed by the key's scopes).

## Sequence diagrams

The diagrams follow the real call order of the handlers. Every response is Problem Details whose `code` and HTTP status are shown on
the arrows back to the client, and every failure after the transaction started rolls it back. Unless a diagram says otherwise it
omits the middleware steps that apply to every call (authentication, `401 UNAUTHENTICATED`, `403 FORBIDDEN` for a missing permission, `423 SETUP_REQUIRED`, `429 RATE_LIMITED`)
and the audit and event writes that do not change the flow. The dispatcher runs the pipeline described in [Request pipeline](#request-pipeline) around every handler.

### First-run setup

`POST /api/v1/setup`. Public and rate limited per IP; `GET /api/v1/setup/status` tells whether it is still needed.

```mermaid
sequenceDiagram
    autonumber
    participant Client
    participant API
    participant Dispatcher
    participant Organization
    participant Identity
    participant DB as PostgreSQL

    Client->>API: POST /api/v1/setup {business, admin, branch, register}
    alt Malformed JSON or invalid fields
        API-->>Client: 400 VALIDATION_FAILED (errors[])
    end
    API->>Dispatcher: CompleteSetupCommand
    Dispatcher->>DB: BEGIN
    Dispatcher->>Organization: Handle
    Organization->>DB: Advisory lock (two wizards cannot run at once)
    Organization->>DB: Read system_state setup_completed and business_settings
    alt Already configured
        Organization-->>Client: 409 SETUP_ALREADY_COMPLETED
    end
    Organization->>DB: Currency exists in organization.currencies
    alt Unknown currency or invalid business settings
        Organization-->>Client: 400 VALIDATION_FAILED
    else Tax id fails the validator of the country (NIT check digit)
        Organization-->>Client: 422 INVALID_TAX_ID
    end
    Organization->>DB: INSERT business_settings, main branch, register Caja 1, terminal (device token hash)
    Organization->>Identity: IIdentityProvisioning.CreateInitialAdmin (Contracts)
    Identity->>DB: Any active administrator?
    alt Administrator exists
        Identity-->>Client: 409 SETUP_ALREADY_COMPLETED
    else Password too short, compromised or containing the username or business name
        Identity-->>Client: 422 PASSWORD_TOO_SHORT or PASSWORD_COMPROMISED or PASSWORD_CONTAINS_USERNAME
    else Invalid username or PIN
        Identity-->>Client: 400 VALIDATION_FAILED
    end
    Identity->>DB: INSERT user with the admin role (Argon2id hash), audit, outbox user.created
    Organization->>DB: system_state setup_completed = true, audit settings.setup.completed
    Dispatcher->>DB: COMMIT
    API-->>Client: 200 OK {branch_id, register_id, admin_user_id, default terminal with its device token (shown once)}
```

### Password login and refresh rotation

`POST /api/v1/auth/login`, then `POST /api/v1/auth/refresh`. The diagram simplifies the lockout bookkeeping: failures are
recorded in `identity.login_attempts` and the user lockout window and threshold come from `settings/security`.

```mermaid
sequenceDiagram
    autonumber
    participant Client
    participant API
    participant Identity
    participant DB as PostgreSQL

    Client->>API: POST /api/v1/auth/login {username, password} (+ X-Device-Token)
    API->>Identity: LoginCommand (no wrapping transaction)
    Identity->>DB: Failed attempts of the IP in the last 15 minutes
    alt 20 failures or more
        Identity-->>Client: 429 RATE_LIMITED (Retry-After)
    end
    Identity->>DB: SELECT user by username
    alt User is locked
        Identity-->>Client: 423 ACCOUNT_LOCKED (Retry-After)
    end
    Identity->>Identity: Verify Argon2id hash (dummy hash for unknown users, same cost)
    alt Wrong password, disabled user or service account
        Identity->>DB: Record the failed attempt, lock the user at the threshold
        Identity-->>Client: 401 INVALID_CREDENTIALS (or 423 ACCOUNT_LOCKED when this attempt locks it)
    end
    Identity->>DB: Record success, INSERT auth_sessions (new family, refresh hash)
    Identity-->>Client: 200 {access_token, refresh_token, expires_in, user, permissions, limits}

    Client->>API: POST /api/v1/auth/refresh {refresh_token}
    API->>Identity: RefreshCommand
    Identity->>DB: SELECT auth_sessions by refresh hash
    alt Unknown, expired or revoked token
        Identity-->>Client: 401 UNAUTHENTICATED
    else Token already used (replay)
        Identity->>DB: Revoke the whole family, audit auth.token.reuse_detected, outbox event
        Identity-->>Client: 401 REFRESH_REUSED
    end
    Identity->>DB: User disabled or terminal revoked?
    alt Yes
        Identity->>DB: Revoke the family
        Identity-->>Client: 401 UNAUTHENTICATED
    end
    Identity->>DB: Mark the token used (only if still unused)
    alt Another request used it first
        Identity->>DB: Revoke the whole family
        Identity-->>Client: 401 REFRESH_REUSED
    end
    Identity->>DB: INSERT the next auth_sessions row (same family, new refresh hash)
    Identity-->>Client: 200 {new access_token, new refresh_token}
```

### Terminal pairing and PIN login

`POST /api/v1/registers/{id}/pairing-codes`, `POST /api/v1/terminals/pair` and `POST /api/v1/auth/pin-login`.

```mermaid
sequenceDiagram
    autonumber
    participant Admin as Administrator
    participant Terminal as POS terminal
    participant API
    participant Organization
    participant Identity
    participant DB as PostgreSQL

    Admin->>API: POST /api/v1/registers/{id}/pairing-codes (settings.branches.manage)
    API->>Organization: CreatePairingCodeCommand
    Organization->>DB: SELECT register
    alt Register not found
        Organization-->>Admin: 404 NOT_FOUND
    end
    Organization->>DB: INSERT terminal_pairing_codes (hash of the 8-character code, expires in 10 minutes)
    Organization-->>Admin: 200 {code, expires_at}
    Admin-->>Terminal: Types the code on the device

    Terminal->>API: POST /api/v1/terminals/pair {code, name, platform}
    API->>Organization: PairTerminalCommand
    Organization->>DB: Consume the code (unused and not expired, single use)
    alt Invalid, expired or already used code
        Organization-->>Terminal: 400 PAIRING_CODE_INVALID
    end
    Organization->>DB: INSERT terminal (SHA-256 of the device token), audit, outbox terminal.paired
    Organization-->>Terminal: 200 {terminal_id, device_token (shown once), register_id, branch_id}

    Terminal->>API: GET /api/v1/terminals/current/cashiers (X-Device-Token)
    API-->>Terminal: 200 {data: cashiers of the branch}

    Terminal->>API: POST /api/v1/auth/pin-login {username or user_id, pin} + X-Device-Token
    API->>Identity: PinLoginCommand
    Identity->>DB: Resolve the terminal by device token hash
    alt Missing, unknown or revoked device token
        Identity-->>Terminal: 401 PIN_NOT_ALLOWED_ON_DEVICE
    end
    Identity->>DB: PIN failures of this terminal in the last 5 minutes
    alt 5 failures or more
        Identity-->>Terminal: 429 PIN_LOCKED_ON_TERMINAL (Retry-After, locked_until)
    end
    Identity->>DB: SELECT user
    alt User locked
        Identity-->>Terminal: 423 ACCOUNT_LOCKED
    end
    Identity->>Identity: Verify PIN (needs a PIN, an enabled non-service user and a role in the terminal's branch)
    alt Wrong PIN or not eligible
        Identity->>DB: INSERT pin_attempts (failed)
        Identity-->>Terminal: 401 INVALID_CREDENTIALS (429 PIN_LOCKED_ON_TERMINAL on the fifth failure)
    end
    Identity->>DB: INSERT auth_sessions bound to terminal, branch and register (12 hours)
    Identity-->>Terminal: 200 {access_token, refresh_token, permissions, branch_id, terminal_id, register_id}
```

### Supervisor override

`POST /api/v1/auth/override`, then the protected call with `X-Override-Token`. The example consumes the token in the handler of
`POST /api/v1/sales/{id}/void`; endpoints whose required permission is the sensitive one consume it in the authorization middleware with the same atomic `UPDATE`.

```mermaid
sequenceDiagram
    autonumber
    participant POS as Cashier POS
    participant API
    participant Identity
    participant Sales
    participant DB as PostgreSQL

    POS->>API: POST /api/v1/auth/override {supervisor_username, pin, permission, context}
    API->>Identity: OverrideCommand (caller must be signed in)
    alt Permission is not a sensitive one
        Identity-->>POS: 400 VALIDATION_FAILED
    end
    Identity->>DB: PIN failures of the terminal (or user) in the last 5 minutes
    alt 5 failures or more
        Identity-->>POS: 429 PIN_LOCKED_ON_TERMINAL
    end
    Identity->>DB: SELECT supervisor, resolve their permissions in the branch of the caller
    alt Wrong PIN, supervisor without PIN or without the permission
        Identity->>DB: INSERT pin_attempts (failed), audit security.override.rejected
        Identity-->>POS: 401 OVERRIDE_INVALID (429 PIN_LOCKED_ON_TERMINAL on the fifth failure)
    end
    Identity->>DB: INSERT override_tokens (SHA-256 of the token, expires in 60 seconds), audit security.override.granted
    Identity-->>POS: 200 {override_token, expires_at, authorized_by, permission}

    POS->>API: POST /api/v1/sales/{id}/void (X-Override-Token)
    API->>Sales: VoidSaleCommand
    Sales->>Sales: Does the cashier hold sales.void?
    alt The role holds it
        Sales->>Sales: Authorized by the cashier (no token consumed)
    else Role lacks it and a token was sent
        Sales->>DB: UPDATE override_tokens SET used_at = now WHERE hash, permission, granted_to = caller, unused, not expired
        alt No row updated (expired, used, other permission or other user)
            Sales-->>POS: 401 OVERRIDE_INVALID
        end
        Sales->>Sales: Authorized by the supervisor (limits of the supervisor's role apply)
    else Role lacks it and no token
        Sales-->>POS: 403 FORBIDDEN (denial audited)
    end
    Sales->>DB: Void continues, audit with authorized_by = supervisor
    Sales-->>POS: 200 sale VOIDED
```

### Open a cash session

`POST /api/v1/cash-sessions`

```mermaid
sequenceDiagram
    autonumber
    participant POS as Cashier POS
    participant API
    participant Dispatcher
    participant Cash
    participant Org as Organization
    participant DB as PostgreSQL

    POS->>API: POST /api/v1/cash-sessions {register_id, opening_float or opening_breakdown, note} + Idempotency-Key
    alt Missing cash.session.open
        API-->>POS: 403 FORBIDDEN
    end
    API->>Dispatcher: OpenCashSessionCommand
    Dispatcher->>DB: BEGIN and check the Idempotency-Key
    alt Same key, same body
        Dispatcher-->>POS: Stored response of the first call
    else Same key, other body
        Dispatcher-->>POS: 409 IDEMPOTENCY_CONFLICT
    end
    Dispatcher->>Cash: Handle
    Cash->>Org: Directory lookup of the register
    alt Register not found
        Cash-->>POS: 404 NOT_FOUND
    else Register inactive or no float sent
        Cash-->>POS: 400 VALIDATION_FAILED
    else Terminal belongs to another register
        Cash-->>POS: 403 FORBIDDEN
    else Breakdown does not add up to the float
        Cash-->>POS: 422 BREAKDOWN_MISMATCH
    end
    Cash->>DB: Advisory lock per register (concurrent openings queue up)
    Cash->>DB: Current OPEN or CLOSING session of the register
    alt A session exists
        Cash-->>POS: 409 SESSION_ALREADY_OPEN (existing session id)
    end
    Cash->>DB: Suggested float (previous float left), next number (cash_session_counters)
    alt Float differs from the suggestion by more than the register threshold and no note
        Cash-->>POS: 422 OPENING_NOTE_REQUIRED
    end
    Cash->>DB: INSERT cash_sessions (OPEN), audit, outbox cash_session.opened
    Dispatcher->>DB: Save idempotency record and COMMIT
    API-->>POS: 201 Created {session} + ETag
```

### Add a line to the cart

`POST /api/v1/sales/{id}/lines` (the DRAFT sale was created before with `POST /api/v1/sales`). The pricing engine is a pure function of the
lines, discounts, tax snapshots and business rounding settings; the diagram only shows where it runs.

```mermaid
sequenceDiagram
    autonumber
    participant POS as Cashier POS
    participant API
    participant Sales
    participant Catalog
    participant DB as PostgreSQL

    POS->>API: POST /api/v1/sales/{id}/lines {variant_id or code, quantity, unit_price?} + If-Match "n"
    alt Missing sales.create
        API-->>POS: 403 FORBIDDEN
    else No If-Match header
        API-->>POS: 428 PRECONDITION_REQUIRED
    else If-Match is not an integer, or both or neither of variant_id and code
        API-->>POS: 400 VALIDATION_FAILED
    end
    API->>Sales: AddSaleLineCommand (inside a transaction)
    Sales->>DB: SELECT sales WHERE id FOR UPDATE, then load sale and lines
    alt Sale not found
        Sales-->>POS: 404 NOT_FOUND
    else version is not n
        Sales-->>POS: 412 VERSION_MISMATCH
    else Sale is not a DRAFT
        Sales-->>POS: 409 SALE_NOT_EDITABLE
    end
    Sales->>Catalog: GetVariant (variant_id) or FindByCode (barcode, then SKU, then scale barcode)
    alt Variant unknown
        Catalog-->>POS: 404 NOT_FOUND
    else Code unknown
        Catalog-->>POS: 404 CODE_NOT_FOUND
    else Code matches several variants
        Catalog-->>POS: 409 CODE_AMBIGUOUS
    else Variant archived
        Catalog-->>POS: 422 VARIANT_INACTIVE
    end
    opt unit_price differs from the catalog price
        Sales->>Sales: RequireOrOverride sales.price.override
        alt Not held and no valid X-Override-Token
            Sales-->>POS: 403 FORBIDDEN (or 401 OVERRIDE_INVALID with a bad token)
        end
    end
    alt Price is zero and the product does not allow it
        Sales-->>POS: 422 ZERO_PRICE_NOT_ALLOWED
    else Quantity invalid for the product (integer for units, 3 decimals for weight)
        Sales-->>POS: 422 INVALID_QUANTITY
    end
    Sales->>Catalog: Resolve tax profile at now (product, then category, then parent categories, then default profile)
    Catalog->>DB: Active rates of the profile valid on the business-local date
    Catalog-->>Sales: Profile snapshot (stored in the line)
    Sales->>Sales: AddLine (merges with a line of the same variant and price, at most 500 lines) then PricingEngine recalculates totals
    alt Line limit reached
        Sales-->>POS: 422 LINE_LIMIT_EXCEEDED
    end
    Sales->>DB: UPDATE with the expected version, INSERT line and taxes (audit when the price was overridden)
    alt Concurrent writer got there first
        Sales-->>POS: 412 VERSION_MISMATCH
    end
    Sales-->>POS: 200 {sale with lines, taxes and totals} + ETag "n+1"
```

### Complete a sale

`POST /api/v1/sales/{id}/complete`. This is the central flow: it runs in one transaction, so a failure at any step leaves no stock movement, ticket number, cash entry or event behind.
The diagram folds the payment checks into one block and leaves out the audit rows.

```mermaid
sequenceDiagram
    autonumber
    participant POS as Cashier POS
    participant API
    participant Dispatcher
    participant Sales
    participant Catalog
    participant Cash
    participant Inventory
    participant Org as Organization
    participant DB as PostgreSQL

    POS->>API: POST /api/v1/sales/{id}/complete {payments[], note} + If-Match "n" + Idempotency-Key
    alt Missing sales.create
        API-->>POS: 403 FORBIDDEN
    else No If-Match header
        API-->>POS: 428 PRECONDITION_REQUIRED
    end
    API->>Dispatcher: CompleteSaleCommand
    Dispatcher->>Dispatcher: Logging, denial audit, validation, card-number scan
    alt Invalid body
        Dispatcher-->>POS: 400 VALIDATION_FAILED
    else A free-text field holds a card number
        Dispatcher-->>POS: 422 SENSITIVE_DATA_REJECTED
    end
    Dispatcher->>DB: BEGIN and advisory lock on the Idempotency-Key
    Dispatcher->>DB: SELECT platform.idempotency_keys
    alt Same key and same body (retry)
        DB-->>Dispatcher: Stored response
        Dispatcher-->>POS: 200 same sale (no second stock movement, ticket or payment)
    else Same key, other body
        Dispatcher-->>POS: 409 IDEMPOTENCY_CONFLICT
    end
    Dispatcher->>Sales: CompleteSaleHandler
    Sales->>DB: SELECT sales WHERE id FOR UPDATE, load sale with lines
    alt Sale not found
        Sales-->>POS: 404 NOT_FOUND
    else Stale If-Match
        Sales-->>POS: 412 VERSION_MISMATCH
    else Not a DRAFT
        Sales-->>POS: 409 SALE_NOT_EDITABLE
    else No lines
        Sales-->>POS: 422 EMPTY_SALE
    end
    Sales->>Cash: ICashSessionGateway.EnsureCanSell(session, cashier)
    Cash->>DB: SELECT cash_sessions WHERE id FOR SHARE
    alt Session missing
        Cash-->>POS: 409 NO_OPEN_CASH_SESSION
    else Session CLOSING or CLOSED
        Cash-->>POS: 409 CASH_SESSION_CLOSED
    else Released session (CASH_SESSION_RELEASED), or held by another cashier and not shared (cash.session.use_shared)
        Cash-->>POS: 403 FORBIDDEN
    end
    Sales->>Cash: IPaymentMethodCatalog (methods of the request)
    alt Method unknown, inactive, not offered in the branch, plugin-only or duplicated payment id
        Sales-->>POS: 400 VALIDATION_FAILED
    end
    Sales->>Catalog: Re-resolve tax profiles of every variant (now)
    Sales->>Sales: Reprice the sale (PricingEngine) with current taxes
    Sales->>Sales: PaymentPlanner: change, cash rounding, reference rules
    alt Payments do not cover the total
        Sales-->>POS: 422 PAYMENT_INSUFFICIENT
    else Non-cash payments exceed what is pending
        Sales-->>POS: 422 NON_CASH_OVERPAYMENT
    else More than 5 payments, missing reference, or tendered below the amount
        Sales-->>POS: 422 TOO_MANY_PAYMENTS or REFERENCE_REQUIRED or TENDERED_LESS_THAN_AMOUNT
    end
    Sales->>Inventory: IInventoryLedger.RecordSale(branch, sale, lines)
    Inventory->>DB: Replay check: SALE movements of this sale already exist?
    Inventory->>DB: INSERT missing stock_levels, then SELECT ... WHERE variant_id = ANY ORDER BY variant_id FOR UPDATE
    Note over Inventory,DB: Rows are locked in ascending variant id order, so concurrent sales cannot deadlock
    alt Not enough stock and variant does not allow negative stock
        Inventory-->>POS: 409 INSUFFICIENT_STOCK (per variant: requested and available)
    end
    Inventory->>DB: INSERT stock_movements (type SALE, unit cost), alerts, outbox stock.movement_recorded
    Inventory-->>Sales: Unit cost per line (stored as cost snapshot)
    Sales->>Org: ITicketNumberAllocator.Allocate(register)
    Org->>DB: SELECT registers FOR UPDATE then UPDATE next_ticket_number + 1
    Org-->>Sales: Ticket number, for example A-00000001
    Sales->>Cash: ICashLedger.RecordSalePayments(session, sale, payments)
    Cash->>DB: SELECT status FOR SHARE, INSERT cash_session_entries (one per payment, change included)
    Sales->>Org: ICurrencyLock.LockOnFirstSale
    Org->>DB: UPDATE business_settings SET currency_locked_at WHERE it is null
    Sales->>DB: UPDATE sale (COMPLETED, ticket, totals) with the expected version, INSERT payments
    alt Concurrent writer changed the sale
        Sales-->>POS: 412 VERSION_MISMATCH
    end
    Sales->>DB: INSERT outbox sale.completed and one payment.captured per payment
    Dispatcher->>DB: Save idempotency record (key, body hash, response)
    Dispatcher->>DB: COMMIT
    API-->>POS: 200 {sale COMPLETED with ticket_number, payments, change} + ETag
    Note over DB: The Worker later delivers the events to the consumers (see the dispatch diagram)
```

### Void a sale

`POST /api/v1/sales/{id}/void`

```mermaid
sequenceDiagram
    autonumber
    participant POS as Cashier POS
    participant API
    participant Sales
    participant Identity
    participant Inventory
    participant Cash
    participant DB as PostgreSQL

    POS->>API: POST /api/v1/sales/{id}/void {reason_code, note} + Idempotency-Key (+ X-Override-Token)
    alt Missing sales.create
        API-->>POS: 403 FORBIDDEN
    end
    API->>Sales: VoidSaleCommand (idempotent, transactional)
    alt reason_code empty
        Sales-->>POS: 422 VOID_REASON_REQUIRED
    end
    Sales->>DB: Void reason exists and is active?
    alt Unknown or inactive reason
        Sales-->>POS: 400 VALIDATION_FAILED
    end
    Sales->>DB: SELECT sales WHERE id FOR UPDATE
    alt Sale not found
        Sales-->>POS: 404 NOT_FOUND
    else Status is not COMPLETED
        Sales-->>POS: 409 SALE_NOT_VOIDABLE
    end
    Sales->>Identity: RequireOrOverride sales.void (role, else X-Override-Token)
    alt Neither the role nor a valid token authorizes it
        Sales-->>POS: 403 FORBIDDEN or 401 OVERRIDE_INVALID
    end
    alt Sale total is above max_void_amount of whoever authorizes
        Sales-->>POS: 403 VOID_AMOUNT_ABOVE_LIMIT
    end
    Sales->>Cash: Session of the sale
    alt Session is not OPEN and the caller lacks sales.void.closed_session
        Sales-->>POS: 403 SESSION_CLOSED
    end
    Sales->>Sales: Fiscal hook BeforeVoid (no-op by default)
    Sales->>Inventory: IInventoryLedger.ReverseSale(sale)
    Inventory->>DB: Lock stock_levels in ascending variant order
    Inventory->>DB: INSERT SALE_VOID movements with the original unit cost (idempotent), resolve open discrepancies
    alt Cash payments were captured
        Sales->>Cash: ICashLedger.RecordSaleRefund(current open session, refunds)
        Note over Sales,Cash: The refund goes to the sale's own session when it is still OPEN, otherwise to the open session of the terminal's register
        alt No open session to take the refund
            Cash-->>POS: 409 NO_OPEN_CASH_SESSION
        end
        Cash->>DB: INSERT cash_session_entries (SALE_REFUND)
    end
    Sales->>DB: UPDATE sale VOIDED, captured payments REFUNDED, audit sale.voided (authorized_by)
    Sales->>DB: INSERT outbox sale.voided and payment.refunded per payment (non-cash flagged for refund outside the till)
    Sales-->>POS: 200 {sale VOIDED}
```

### Close a cash session

`POST /api/v1/cash-sessions/{id}/start-closing`, `/declare`, `/close` and `GET /api/v1/cash-sessions/{id}/z-report`.
`POST .../cancel-closing` returns a CLOSING session to OPEN. The difference rules read the tolerance snapshotted in the session.

```mermaid
sequenceDiagram
    autonumber
    participant POS as Cashier POS
    participant API
    participant Cash
    participant Sales
    participant Identity
    participant DB as PostgreSQL

    POS->>API: POST /api/v1/cash-sessions/{id}/start-closing (cash.session.close)
    API->>Cash: StartClosingCommand
    Cash->>DB: SELECT cash_sessions FOR UPDATE (waits for sales in flight, which hold FOR SHARE)
    alt Session not found
        Cash-->>POS: 404 NOT_FOUND
    else Not the session's cashier nor a supervisor
        Cash-->>POS: 403 FORBIDDEN
    else Session is not OPEN
        Cash-->>POS: 409 SESSION_NOT_OPEN
    end
    Cash->>DB: UPDATE status CLOSING, audit
    Cash-->>POS: 200 {session CLOSING}
    Note over Sales,DB: From now on a checkout on this session answers 409 CASH_SESSION_CLOSED

    POS->>API: POST /api/v1/cash-sessions/{id}/declare {counted_cash or breakdown, method_counts, float_left}
    API->>Cash: DeclareCashCommand
    Cash->>DB: Lock the session
    alt Session is not CLOSING
        Cash-->>POS: 409 SESSION_NOT_CLOSING
    else Breakdown does not add up to counted_cash
        Cash-->>POS: 422 BREAKDOWN_MISMATCH
    else Unknown payment method or a cash method in method_counts, or counted_cash missing
        Cash-->>POS: 400 VALIDATION_FAILED
    end
    Cash->>DB: Expected cash from cash_session_entries and cash_movements
    Cash->>Cash: Difference = counted cash minus expected cash, compared with the tolerance
    Cash->>DB: UPDATE counted_cash, float_left, declared counts
    Cash-->>POS: 200 {expected_cash, counted_cash, difference, tolerance, out_of_tolerance}

    POS->>API: POST /api/v1/cash-sessions/{id}/close {note}
    API->>Cash: CloseCashSessionCommand
    Cash->>DB: Lock the session
    alt Session is not CLOSING
        Cash-->>POS: 409 SESSION_NOT_CLOSING
    end
    Cash->>Sales: ISalesSessionProbe.GetBlockingSales(session)
    alt DRAFT or PARKED sales remain
        Cash-->>POS: 409 OPEN_SALES_PENDING
    else PENDING payments remain
        Cash-->>POS: 409 PENDING_PAYMENTS
    end
    alt Nothing was declared
        Cash-->>POS: 409 NOT_DECLARED
    end
    opt Difference beyond the tolerance
        Cash->>Identity: RequireOrOverride cash.difference.approve
        alt No approval and no valid X-Override-Token
            Cash-->>POS: 403 DIFFERENCE_APPROVAL_REQUIRED
        end
        alt No explanation in the note
            Cash-->>POS: 422 REASON_REQUIRED
        end
    end
    Cash->>DB: UPDATE status CLOSED (expected, counted, difference, approved_by)
    Cash->>DB: INSERT cash_session_method_totals and an automatic vault-drop movement (counted cash minus float left)
    Cash->>DB: Audit cash.session.closed, outbox cash_session.closed (and cash_session.difference_detected when the difference is not zero)
    Cash-->>POS: 200 {session CLOSED}

    POS->>API: GET /api/v1/cash-sessions/{id}/z-report (Accept: application/pdf for the PDF)
    API->>Cash: GetZReportQuery
    alt Session is not CLOSED
        Cash-->>POS: 409 INVALID_STATE
    end
    Cash-->>POS: 200 Z report (JSON or PDF)
```

### Integration event dispatch

Outbox to inbox. The producer is any command (for example the checkout above); delivery is asynchronous and runs in the Worker.

```mermaid
sequenceDiagram
    autonumber
    participant Handler as Command handler (API)
    participant DB as PostgreSQL
    participant Worker as Worker (OutboxProcessor)
    participant Customers as Customers consumer
    participant Reporting as Reporting consumer
    participant Catalog as Catalog consumer

    Handler->>DB: INSERT platform.outbox (type sale.completed, payload, schema_version) inside the business transaction
    Handler->>DB: COMMIT (the event exists only if the change committed)
    loop Every PollInterval (1 s) when idle
        Worker->>DB: BEGIN, SELECT next undispatched event FOR UPDATE SKIP LOCKED
        Note over Worker,DB: Pending, attempts below the maximum, next_attempt_at reached, ordered by occurred_at
        alt No event
            DB-->>Worker: Nothing to do
        else Event found
            loop Every handler registered for the event type
                Worker->>DB: INSERT platform.inbox (event_id, handler) ON CONFLICT DO NOTHING
                alt Already processed by this handler
                    DB-->>Worker: 0 rows, skip it
                else First time
                    Worker->>Customers: SaleCompleted (customer statistics, skips Consumidor final)
                    Customers->>DB: UPSERT customer_stats and customer_product_stats
                    Worker->>Reporting: SaleCompleted (facts)
                    Reporting->>DB: UPSERT sales_daily_facts and payments_daily_facts by business day
                    Worker->>Catalog: SaleCompleted (units sold)
                    Catalog->>DB: UPSERT variant_daily_sales
                end
            end
            alt A handler threw
                Worker->>DB: ROLLBACK (handler effects and inbox rows disappear)
                Worker->>DB: UPDATE outbox attempts + 1, last_error, next_attempt_at = now + backoff (5 s doubling, up to 5 min)
            else All handlers succeeded
                Worker->>DB: UPDATE outbox SET dispatched_at = now, COMMIT
            end
        end
    end
```

### Webhook delivery

Fan-out inside the outbox transaction, sending outside it. The worker leases due deliveries with `FOR UPDATE SKIP LOCKED`, so replicas never send the same one twice.

```mermaid
sequenceDiagram
    autonumber
    participant Outbox as Worker (OutboxProcessor)
    participant DB as PostgreSQL
    participant Sender as Worker (delivery loop)
    participant Receiver as Receiver endpoint

    Outbox->>DB: BEGIN, dispatch the event to the module handlers
    Outbox->>DB: INSERT integrations.webhook_deliveries, one per ACTIVE subscription that matches (unique subscription_id + event_id)
    Outbox->>DB: UPDATE outbox SET dispatched_at, COMMIT
    loop Every DeliveryPollInterval (2 s) when idle
        Sender->>DB: UPDATE deliveries SET leased_until = now + 30 s WHERE due, no earlier unfinished delivery of the same entity_key, subscription ACTIVE (SKIP LOCKED)
        Sender->>Receiver: POST event envelope, X-POS-Signature v1=HMAC(secret, timestamp.body), 10 s timeout (outside any transaction)
        alt 2xx
            Sender->>DB: attempt logged, delivery SUCCEEDED, consecutive_failures = 0
        else Failure (timeout, network, blocked address, 3xx, 4xx, 5xx)
            Sender->>DB: attempt logged, consecutive_failures + 1
            alt Attempts left (7 in total)
                Sender->>DB: RETRYING, next_attempt_at = now + 30 s, 2 min, 10 min, 1 h, 6 h or 24 h (+/- 20 %)
            else Last attempt
                Sender->>DB: DEAD (manual redeliver only)
            end
            opt consecutive_failures reaches 50
                Sender->>DB: subscription SUSPENDED, audit integrations.webhook.suspended, event webhook.suspended
            end
        end
    end
```

### Product CSV import

`POST /api/v1/imports/products`, `GET /api/v1/imports/{id}` and `POST /api/v1/imports/{id}/apply`. Validation and application run in the Worker
(`catalog.import-jobs`, every 2 seconds); a job is claimed with `FOR UPDATE SKIP LOCKED` and claims older than 30 minutes are released.
Validation also stores one row per CSV line in `catalog.import_job_rows` (status `VALID`, `ERROR` or `WARNING`, the action, the values read and the issues), written with binary COPY and
replaced on every validation. `GET /api/v1/imports/{id}/rows?status=&cursor=&limit=` pages through them by row number; they are deleted when the job is applied.

```mermaid
sequenceDiagram
    autonumber
    participant Client
    participant API
    participant Catalog
    participant Assets as Asset store
    participant DB as PostgreSQL
    participant Worker

    Client->>API: POST /api/v1/imports/products (multipart: file, mode, delimiter, skip_invalid, create_missing_categories)
    alt Missing catalog.import
        API-->>Client: 403 FORBIDDEN
    else Larger than 20 MB
        API-->>Client: 413 FILE_TOO_LARGE
    else Not multipart, no file field, bad mode or delimiter
        API-->>Client: 400 VALIDATION_FAILED
    end
    API->>Catalog: UploadProductImportCommand
    Catalog->>Catalog: Parse the CSV
    alt Not UTF-8
        Catalog-->>Client: 422 INVALID_ENCODING
    else Empty file or no sku header
        Catalog-->>Client: 422 MISSING_HEADER
    else More than 50,000 rows
        Catalog-->>Client: 413 FILE_TOO_LARGE
    end
    Catalog->>Assets: Save the file (platform.assets and the asset folder)
    Catalog->>DB: INSERT catalog.import_jobs (UPLOADED), audit
    Catalog-->>Client: 202 Accepted {job id, status UPLOADED} + Location

    loop Every 2 seconds
        Worker->>DB: Claim the oldest UPLOADED or APPLYING job (FOR UPDATE SKIP LOCKED)
    end
    Worker->>Catalog: ValidateImportJobCommand (acting as the uploader)
    Catalog->>Assets: Open the CSV
    Catalog->>Catalog: Plan every row without writing (create, update, unchanged, error)
    Catalog->>Assets: Save errors.csv when there are issues
    Catalog->>DB: Replace the rows of the job in import_job_rows (COPY)
    Catalog->>DB: UPDATE job VALIDATED with the counters (FAILED when the file cannot be read)

    Client->>API: GET /api/v1/imports/{id}
    API-->>Client: 200 {status VALIDATED, counters, error_report_asset_id}
    Client->>API: POST /api/v1/imports/{id}/apply
    API->>Catalog: ApplyImportJobCommand
    alt Job is not VALIDATED
        Catalog-->>Client: 409 JOB_NOT_VALIDATED
    else Already applying or completed
        Catalog-->>Client: 409 JOB_ALREADY_APPLIED
    end
    Catalog->>DB: UPDATE job APPLYING
    Catalog-->>Client: 202 Accepted

    Worker->>DB: Claim the APPLYING job
    Worker->>Catalog: ApplyImportJobWorkCommand
    Catalog->>Catalog: Plan again against the current catalog
    alt Invalid rows and skip_invalid is false
        Catalog->>DB: UPDATE job FAILED (nothing applied)
    else
        Catalog->>DB: Create and update products and variants in batches of 1,000, outbox product.created, product.updated, price.changed
        Catalog->>DB: DELETE the import_job_rows of the job
        Catalog->>DB: UPDATE job COMPLETED, audit, outbox import.completed
    end
    Client->>API: GET /api/v1/imports/{id}
    API-->>Client: 200 {status COMPLETED or FAILED, created, updated, unchanged, errors}
```

### Backup and restore

`POST /api/v1/backups` and `POST /api/v1/backups/{id}/restore` (the same logic backs `pos backup` and `pos restore`). A backup is also taken daily by the
worker (`platform.scheduled-backup`).

```mermaid
sequenceDiagram
    autonumber
    participant Admin as Administrator
    participant API
    participant Platform
    participant DB as PostgreSQL
    participant Files as Backup folder and asset store

    Admin->>API: POST /api/v1/backups (system.backups.manage)
    API->>Platform: CreateBackupCommand
    alt Backups:EncryptionKey missing or not 32 bytes
        Platform-->>Admin: 409 BACKUP_NOT_CONFIGURED
    end
    Platform->>DB: Try the backup advisory lock
    alt Another backup or restore is running
        Platform-->>Admin: 409 BACKUP_IN_PROGRESS
    end
    Platform->>DB: INSERT backups (RUNNING), dump every table consistently
    Platform->>Files: ZIP of the tables, the asset files and manifest.json, encrypted with AES-256-GCM into .opbak
    Platform->>Files: Decrypt again and compare the manifest (verification)
    Platform->>DB: UPDATE backups COMPLETED (size, SHA-256), audit, prune by retention (7 daily, 4 weekly, 12 monthly)
    Platform-->>Admin: 200 {backup}

    Admin->>API: POST /api/v1/backups/{id}/restore {password, confirmation: RESTAURAR}
    API->>Platform: RestoreBackupCommand
    alt Confirmation phrase is not RESTAURAR
        Platform-->>Admin: 400 VALIDATION_FAILED
    end
    Platform->>DB: Verify the administrator's password
    alt Wrong password
        Platform->>DB: Audit system.backup.restore_denied
        Platform-->>Admin: 401 INVALID_CREDENTIALS
    end
    alt Key not configured
        Platform-->>Admin: 409 BACKUP_NOT_CONFIGURED
    else Backup unknown, not completed or its file is gone
        Platform-->>Admin: 404 NOT_FOUND
    else Another backup or restore running
        Platform-->>Admin: 409 BACKUP_IN_PROGRESS
    end
    Platform->>Files: SHA-256 of the file
    alt Differs from the stored checksum
        Platform-->>Admin: 422 BACKUP_CHECKSUM_MISMATCH
    end
    Platform->>Files: Open, decrypt and read the manifest
    alt Wrong key or tampered file
        Platform-->>Admin: 422 DECRYPTION_FAILED
    else Unreadable manifest or tables that do not match this version
        Platform-->>Admin: 422 BACKUP_INCOMPATIBLE
    else Backup has migrations this code does not know
        Platform-->>Admin: 409 BACKUP_NEWER_THAN_CORE
    end
    Platform->>Files: Take a PRE_RESTORE backup of the current state
    Platform->>DB: platform.system_state maintenance mode = true
    Note over API,DB: Every other request now answers 503 MAINTENANCE_MODE (Retry-After 30), except /health
    Platform->>Files: Restore the asset files (SHA-256 checked)
    Platform->>DB: Truncate and reload every table (owner connection, ConnectionStrings:Migrations)
    Platform->>DB: Apply migrations (backups from older versions migrate forward)
    alt Anything fails
        Platform->>DB: Maintenance mode = false
        Platform-->>Admin: 500 INTERNAL_ERROR (database not changed)
    end
    Platform->>DB: Maintenance mode = false, audit system.restore.completed, outbox system.restored
    Platform-->>Admin: 200 {tables, rows, asset_files, pre_restore_backup_id}
    Note over Admin,API: With Backups:RestartAfterRestore the API stops itself 2 seconds later so the orchestrator restarts it
```

## Webhooks

Webhooks deliver the events of the outbox to external HTTPS endpoints, at least once, signed, with retries and a dead-letter queue (API-02). They are
managed with `integrations.webhooks.manage` (see [Integrations](#integrations) in the API tables) and need `Integrations:SecretsKey` (below).

**Subscriptions.** `POST /api/v1/webhooks` takes `url` (HTTPS, at most 2048 characters, no credentials in it), `description` (at most 200) and
`event_types` (1 to 100 entries of `GET /events/types`; a prefix wildcard such as `sale.*` or `*` for everything is accepted). An unknown type is
`422 UNKNOWN_EVENT_TYPE` and a URL whose host is, or resolves to, a blocked address is `422 WEBHOOK_URL_INVALID`. The server generates the secret
(`whsec_` plus 32 random bytes in base64url), returns it **once** in the `201` (or when rotating) and stores it encrypted. Status is `ACTIVE`,
`DISABLED` or `SUSPENDED`; a disabled or deleted subscription cancels its pending deliveries.

**Event envelope.** The body of every delivery is the event as stored in the outbox, with the payload in snake_case:

```json
{ "id": "0190a1b2-0000-7000-8000-000000000001", "type": "sale.completed", "occurred_at": "2023-11-14T22:13:20.0000000Z", "branch_id": null,
  "actor_id": null, "schema_version": 1, "payload": { "sale_id": "s-1", "total": "12500.0000" } }
```

**Request.** `POST <url>` with `Content-Type: application/json` and these headers:

| Header | Value |
| --- | --- |
| `X-POS-Event-Id` | Id of the event; the same on every retry and on a redelivery. Receivers deduplicate on it |
| `X-POS-Event-Type` | Event type, for example `sale.completed` |
| `X-POS-Delivery-Id` | Id of this delivery |
| `X-POS-Timestamp` | Unix time in seconds |
| `X-POS-Signature` | `v1=<hex>` where `<hex>` is `HMAC-SHA256(secret, timestamp + "." + body)` in lower-case hexadecimal. During the 24 hours after a rotation it carries two signatures, `v1=<new>,v1=<previous>`: accept the request when any of them matches |

**Verifying the signature.** Use the raw body bytes exactly as received, recompute the HMAC with your secret and compare in constant time; reject
timestamps that are too old (five minutes is a sensible window). Reference example, checked byte for byte by the test
`WebhookSignerTests.Sign_ReferenceExample_MatchesTheDocumentedSignature`:

| Item | Value |
| --- | --- |
| secret | `whsec_test_secret` |
| `X-POS-Timestamp` | `1700000000` |
| body | `{"id":"0190a1b2-0000-7000-8000-000000000001","type":"sale.completed","occurred_at":"2023-11-14T22:13:20.0000000Z","branch_id":null,"actor_id":null,"schema_version":1,"payload":{"sale_id":"s-1","total":"12500.0000"}}` |
| signed text | `1700000000.` followed by the body |
| expected signature | `a5c3307227bab15418853a7758e544f3600a68efe45f1f8a3b9c56d743870eb0` |
| with the previous secret `whsec_previous_secret` | `116ae8b33c01bf49755b281eb0718857cefbc78369b890452e6541779e92b5ae` (the header then reads `v1=a5c3...0eb0,v1=116a...5ae`) |

```bash
printf '%s' '1700000000.{"id":"0190a1b2-0000-7000-8000-000000000001","type":"sale.completed","occurred_at":"2023-11-14T22:13:20.0000000Z","branch_id":null,"actor_id":null,"schema_version":1,"payload":{"sale_id":"s-1","total":"12500.0000"}}' \
  | openssl dgst -sha256 -hmac 'whsec_test_secret'
```

**Success, retries and dead letter.** Any `2xx` within 10 seconds is a success; a timeout, network error, blocked address at connect time, `3xx` (redirects
are never followed), `4xx` or `5xx` is a failure. A delivery gets up to 7 attempts (the first and 6 retries) waiting 30 s, 2 min, 10 min, 1 h, 6 h
and 24 h, each with +/- 20 % jitter; after the last failure it is `DEAD` and only a manual `POST /webhook-deliveries/{id}/redeliver` sends it again.
Every attempt is logged (status, response code and time, the first 1024 bytes of the answer, error) and finished deliveries are purged after 30 days.

**Suspension.** Each failed attempt adds one to the subscription's `consecutive_failures` and a success resets it. At 50 the subscription becomes
`SUSPENDED`: its pending deliveries wait (they are neither attempted nor dropped), `integrations.webhook.suspended` is audited and the event
`webhook.suspended` is published. `PATCH` with `status` `ACTIVE` resets the counter and resumes the queue.

**Ordering and duplicates.** Delivery is at least once. Order is guaranteed per entity and subscription: a delivery is not attempted while an earlier
one of the same subscription and `entity_key` is still `PENDING` or `RETRYING`. The `entity_key` is the value of the `<prefix>_id` property of the
payload (`sale.completed` uses `sale_id`, `customer.updated` uses `customer_id`), except where the id has another name (`purchase_order.*` uses `order_id`,
`cash_session.*` uses `session_id`, `modifier_group.*` uses `group_id`, `stock.count_posted` uses `count_id`, `stock.transfer_*` uses `transfer_id`, and a few
more are mapped explicitly), or the event id when there is none (no ordering). A `DEAD` delivery does not
block the next ones. Receivers must deduplicate on `X-POS-Event-Id`.

**SSRF protection.** Outbound calls use a dedicated HTTP client without redirects and a connect callback that resolves DNS and refuses loopback,
private, link-local, CGNAT, multicast and unspecified addresses at the moment of connecting (so DNS rebinding does not help). The URL check at creation
rejects the same hosts with `WEBHOOK_URL_INVALID`.

**Configuration.**

| Key | Purpose |
| --- | --- |
| `Integrations__SecretsKey` | AES-256 key, base64 of 32 bytes (`openssl rand -base64 32`), never stored in the database. Without it creating or rotating a secret answers `503 SECRETS_KEY_NOT_CONFIGURED`, deliveries already queued wait without consuming retries, and a warning is logged at startup |
| `Integrations__AllowPrivateNetworks` | `true` lets webhooks and plugins reach loopback and private networks (on-premise receivers, tests). Default `false` |
| `Integrations__AllowInsecureHttp` | `true` accepts `http://` URLs; honored in Development only |

## Plugins

A plugin is an HTTP service that the administrator deploys; the core never loads third-party code. It is installed from a signed registry, gets its own
service account with exactly the permissions the administrator approved, receives events as signed webhooks, and can implement hooks the core calls
over HTTP (API-03). Everything is behind `plugins.manage` and audited. The working example is [`samples/hello-plugin`](samples/hello-plugin).

**Manifest (`plugin.json`).**

| Field | Rule |
| --- | --- |
| `id` | Reverse-DNS identifier, `^[a-z0-9]+(\.[a-z0-9-]+)+$`, at most 100 characters (`co.openpos.hello`) |
| `name`, `version` (SemVer 2.0), `author`, `license`, `homepage?`, `description?` | Metadata |
| `core_compat` | Range of core versions, for example `>=0.5.0 <1.0.0` (operators `>= > <= < =`, `^`, `~`) |
| `permissions` | Permission codes the plugin asks for; the install must approve exactly this list |
| `events` | Event types (or wildcards) it subscribes to; delivered to `events_path` (default `/pos/events`) |
| `hooks` | Contracts it implements (`Diagnostics`, later `PaymentProvider`, `FiscalProvider`, `ReceiptChannel`) with `blocking` per operation |
| `settings_schema` | JSON Schema (draft 2020-12) of its settings; `"x-secret": true` marks fields that are never returned |
| `ui_extensions` | Free list that the core stores and exposes to the frontend |

**Signing.** The manifest is signed byte for byte, so do not reformat it after signing. The signature is base64 of an ECDSA P-256 / SHA-256
signature of the exact bytes of the file (what `openssl dgst -sha256 -sign` produces; see the sample's README for the commands). A registry source
lists the public keys it trusts (PEM); a manifest is accepted when any of them verifies it, otherwise `422 PLUGIN_SIGNATURE_INVALID`.

**Registry.** A source is the HTTPS URL of a JSON index, fetched with the outbound client (SSRF rules included) and cached for 5 minutes. There is no
default registry (the project does not publish one yet); `Integrations__Plugins__DefaultRegistry__Name`, `__Url` and `__TrustedKeys__0` seed one at startup.

```json
{ "plugins": [ { "id": "co.openpos.hello", "name": "Hello plugin", "description": "...",
  "versions": [ { "version": "1.0.0", "core_compat": ">=0.4.0 <1.0.0", "manifest_url": "https://example.org/hello/plugin.json", "signature": "<base64>" } ] } ] }
```

**Install, upgrade, uninstall.**

1. `POST /api/v1/plugins` with `{ id, version, source_id, base_url, approved_permissions }` downloads the manifest and checks the signature, that `id`
   and `version` match, `core_compat` against the running core (`409 PLUGIN_INCOMPATIBLE`; development builds compare without the prerelease) and that
   `approved_permissions` equals `permissions` (`422 VALIDATION_FAILED` with the difference). A permission that does not exist, or that would allow
   escalation (`plugins.manage`, `integrations.*`, `roles.manage`, `users.create`, `users.update`, `system.keys.manage`), is `403 PLUGIN_PERMISSION_DENIED`.
   `base_url` goes through the same SSRF validation as a webhook URL; an installed plugin is `409 PLUGIN_ALREADY_INSTALLED`.
2. In one transaction it creates the service account `plugin:<id>` (no password or PIN) with an immutable system role `plugin:<id>` holding exactly the approved
   permissions, an API key, a signing secret and, when the plugin declares events, its own webhook subscription (`owner_plugin_id`, URL
   `base_url + events_path`, same secret). The `201` returns `api_key` (`pos_sk_...`, for the plugin to call the core) and `signing_secret` once. A call
   with that key to anything outside the approved permissions is `403`. The plugin's subscription cannot be edited or deleted through `/webhooks` (`409 PLUGIN_OWNED`).
3. Status is `ACTIVE`, `DISABLED`, `ERROR` or `UNINSTALLED`. `disable` disables the account (its key gets `401`) and the subscription; `enable` reverses it.
   A plugin goes to `ERROR` when its subscription is suspended or a blocking hook times out 5 times in a row; `enable` recovers it.
4. `POST /plugins/{id}/upgrade` with `{ version, approved_permissions }` repeats the checks, moves the role to the new permissions, keeps the account, key,
   secret and settings, and revalidates the settings against the new schema (`422 PLUGIN_SETTINGS_INVALID` leaves everything as it was).
5. `DELETE /plugins/{id}` revokes the key, disables the account, deletes the subscription and leaves the plugin `UNINSTALLED` with its settings, so a
   reinstall recovers them; `?purge=true` also deletes the settings and the record. The data a plugin keeps in its own service is its own.

**Settings.** `GET`/`PUT /plugins/{id}/settings` validate against `settings_schema` (`422 PLUGIN_SETTINGS_INVALID` lists the errors by path), store the
document encrypted, and return `x-secret` fields as `null` with `"<field>_set": true`; a PUT that omits a secret field keeps the stored value.

**Hooks and lifecycle calls.** The core calls `POST {base_url}/pos/hooks/{contract}/{operation}` with `{ id, plugin_id, contract, operation, payload }`, signed
like a webhook (same `X-POS-*` headers) and with a 3 second timeout. An inactive plugin, or one without the contract, counts as "no provider". When a
**blocking** operation times out or fails, the core operation answers `504 PLUGIN_HOOK_TIMEOUT` or `503 PROVIDER_UNAVAILABLE`; a non-blocking one is
logged and the operation continues. This release ships the `Diagnostics.ping` contract only (`POST /plugins/{id}/ping` returns latency and the answer,
or `TIMEOUT`/`FAILED`); the concrete contracts arrive with their features. The core also notifies `POST {base_url}/pos/lifecycle` with
`{ "event": "installed|enabled|disabled|upgraded|uninstalled|settings_changed", "purge": false }` (signed, never blocking).

**Verifying calls in the plugin.** Events, hooks and lifecycle calls use the same signature as webhooks, with the plugin's `signing_secret`; the sample
shows the check in `RequestSignature.cs`.

**Sample.** [`samples/hello-plugin`](samples/hello-plugin) is an ASP.NET minimal API (AGPL) that verifies the signature, records `sale.completed`, answers
`Diagnostics.ping` and ships a `plugin.json` signed with a test key (the private key is public: never trust that key in production). The integration tests
start it in Kestrel with a local registry index and `Integrations:AllowPrivateNetworks=true` and walk through the whole lifecycle.

## Offline and sync

A terminal keeps selling when the connection to the server drops (OFF-01 to OFF-04). This repository is the **server** side: the endpoints, the signed
data a terminal needs and the rules it must follow. The client application (outage detection, the encrypted local store, the totals engine, the queue
and the printing) is not part of it. The design decisions are in ADR 0017; the module is `Sync` (schema `sync`).

```mermaid
sequenceDiagram
    participant T as Terminal
    participant API as API
    T->>API: POST /terminals/current/ticket-blocks (online)
    API-->>T: { id, prefix, range_from, range_to }
    T->>API: GET /terminals/current/offline-bundle
    API-->>T: { bundle (JSON string), signature, key_id }
    Note over T: verifies signature with the pinned key,<br/>keeps users, methods and settings
    Note over T,API: the connection drops
    T->>T: sells with the bundle, the local catalog and a block number,<br/>queues sale.completed_offline with a UUID v7 op_id
    Note over T,API: the connection returns
    T->>API: POST /sync/push (1 to 100 operations)
    API-->>T: one result per operation: APPLIED, DUPLICATE, CONFLICT or REJECTED
    T->>API: GET /sync/pull?since=cursor
    API-->>T: catalog changes, customers, bundle_changed, next_cursor
```

### Signed offline bundle

`GET /api/v1/terminals/current/offline-bundle` (header `X-Device-Token`) answers

```json
{ "bundle": "{\"terminal_id\":\"...\",\"register_id\":\"...\", ...}", "signature": "MEUCIQ...", "key_id": "3f9a0c1d2b7e4a58" }
```

`bundle` is a **string** that holds a JSON document. It is never re-serialized: the server signs the exact characters it sends. The document is

| Field | Content |
| --- | --- |
| `terminal_id`, `register_id`, `branch_id` | Where the bundle is valid |
| `issued_at`, `expires_at` | UTC, whole seconds; `expires_at` is `issued_at` plus 24 hours. After it the terminal must not sell offline |
| `business` | `currency`, `minor_units`, `currency_symbol`, `prices_include_tax`, `rounding_mode`, `cash_rounding_increment`, `require_discount_reason`, `timezone`, `locale`, `legal_name`, `trade_name`, `tax_id`, `address`, `city`, `country_code` |
| `payment_methods` | `id`, `code`, `name`, `type`, `requires_reference`, `opens_drawer`, `offline_allowed` (false for `STORE_CREDIT` and for methods that go through a gateway plugin) |
| `users` | Active users with a PIN who may work in the terminal's branch (or everywhere) and hold `sales.create` or `cash.session.open`, never service accounts: `id`, `username`, `display_name`, `pin_hash`, `permissions[]` |
| `catalog_cursor` | The `catalog_version` the terminal's local catalog must have reached (the cursor of the last catalog change) |

**What is signed, byte by byte.** `signature` is the base64 (standard alphabet, with padding) of an ECDSA signature on curve P-256 with SHA-256 over the
**UTF-8 bytes of the `bundle` string**, exactly as received, with no normalization of any kind. The signature is the 64-byte IEEE P1363 form (`r` and
`s`, 32 bytes each, big endian, concatenated; WebCrypto and most libraries produce and verify this form). A client may also accept the ASN.1 DER form.

**Pinning the key.** `GET /api/v1/sync/bundle-key` (public) answers `{ "public_key": "-----BEGIN PUBLIC KEY-----...", "key_id", "algorithm": "ECDSA-P256-SHA256" }`.
The terminal reads it **once, when it is paired**, over the same channel it used to pair, and stores it; the `key_id` is the first 8 bytes of the SHA-256 of
the DER `SubjectPublicKeyInfo`, in hex. On every bundle the client checks, in this order: the signature against the pinned key (a mismatch means the bundle
or the key changed: refuse it and tell an administrator), `terminal_id` equal to its own, and `expires_at` in the future. Never replace the pinned key
with one fetched later without the administrator pairing the terminal again. The key is `Sync:BundleSigningKey` (a PEM, outside the database; see
Configuration). Without it both endpoints answer `503 SYNC_SIGNING_KEY_NOT_CONFIGURED`.

**`pin_hash` and its accepted risk.** The user story requires validating a PIN while offline, so the Argon2id hash of each eligible user travels in the
bundle exactly as it is stored: `$argon2id$v=19$m=19456,t=2,p=1$<salt>$<tag>` (Argon2id version 0x13, the PIN as UTF-8 with no secret or associated data,
16-byte salt and 32-byte tag, both base64 without padding; the cost parameters are those of `Security:PasswordHashing`, 19 MiB, 2 iterations, 1 lane by
default, and each hash carries its own). The client verifies a typed PIN by recomputing the tag with the parameters in the string and comparing it in
constant time. The risk is accepted (ADR 0017, decision 5): whoever holds the device and its token can attack a short PIN by brute force, because the
server does not know the PINs and cannot issue another verifier. The mitigations are: only users of the terminal's branch with sales or cash permissions are
included, the bundle expires after 24 hours, the client must keep it in an encrypted local store, revoking the terminal makes its token useless, and a
PIN can be reset at any time (`POST /users/{id}/reset-pin`), which the terminal learns on the next bundle (`bundle_changed` in the pull). The audit entries
of a bundle (`sync.offline_bundle.issued`) never contain the hashes.

**Who did it: the operator is claimed, not authenticated.** `POST /sync/push` is authenticated by the device token only, and the user that sold or moved cash travels in the
document (ADR 0017, decision 6; there is no operator authentication on the push, by design). A stolen token can therefore claim any user of the bundle. The audit entries
written while an offline operation is applied (`customers.customer.created`, `cash.movement.recorded`, `cash.session.late_sync`) carry the `terminal_id` of the pushing device
and `source: "offline_sync"` in `after`, and `operator_claimed_by_terminal: true` when they name a user (`actor_id`): read that user as what the terminal said, and the
terminal as what the server verified. The mitigations are those of the PIN hash above: the bundle expires in 24 hours, revoking the terminal makes its token useless, and a lost terminal's
queue is attributable to it through the `terminal_id` of every entry.

### Ticket blocks and provisional numbers

Ticket numbers belong to the register's counter. `POST /api/v1/terminals/current/ticket-blocks` takes the next `ticket_block_size` numbers (default 200)
under the lock of the register row and answers `201 { id, prefix, range_from, range_to }`: the terminal may print `prefix` plus the number, zero padded to
8 digits like the online tickets, for any number in the range. A terminal holds at most **two blocks that are not used up**; a third request is
`409 TICKET_BLOCK_LIMIT`. Numbers a terminal never uses stay as gaps in the register's series (a fiscal plugin that needs continuity defines its own
sub-ranges). Revoking a terminal or deactivating a register closes its blocks.

Reserve the next block while there is still connection, before the current one runs out. If the terminal has no block it sells with a **provisional
number** `OFF-<terminal_id>-<sequence>` (at most 40 characters): when the sale is synchronized the server gives it the next consecutive number of the
register, stores the provisional one in `provisional_ticket_number` and answers the real number in `server_ticket_number`. The terminal must then show
the real number in later reprints. In `sale.completed_offline`, a number inside a block needs its `ticket_block_id`; the server checks that the number is in
the block of that terminal and has not been used (`REJECTED TICKET_NUMBER_INVALID` otherwise).

### Push

`POST /api/v1/sync/push` with the header `X-Device-Token` and no user token (the access tokens of a terminal that was offline for hours have expired; the
user of each operation travels in its payload):

```json
{ "terminal_id": "<own terminal>", "operations": [
  { "op_id": "0190a1b2-...-7...", "type": "sale.completed_offline", "client_created_at": "2026-12-07T15:04:05Z", "payload": { "sale": { } } } ] }
```

| Rule | Detail |
| --- | --- |
| Envelope | 1 to 100 operations; `terminal_id` must be the terminal of the token (`403 TERMINAL_MISMATCH`); `op_id` is a UUID v7 generated by the client |
| Idempotency | Every `op_id` that was processed is stored with its result. Sending it again, in the same batch or another one, answers the original result with status `DUPLICATE` and does nothing: retry freely after a timeout |
| Revocation | Every operation checks, under a row lock, that the terminal is still active. If it was revoked (or its register deactivated) while the batch ran, the batch stops: the operations already applied stay, the rest are neither applied nor recorded, and the push answers `401` |
| Concurrency | The pushes of one instance are bounded (`Sync__MaxConcurrentPushes`, 16): when no slot frees up within `Sync__PushQueueTimeoutSeconds` (10), or the lock of the terminal stays held by another push for `Sync__BatchLockTimeoutSeconds` (30), the answer is `503 SYNC_BUSY` with `Retry-After`: send the same batch again. Nothing of it was applied |
| Order | A batch runs under a lock per terminal and in the order of the millisecond timestamp inside each `op_id` (a UUID v7), whatever the order of the body; operations of the same millisecond run in the order of the body (the random bits of the id say nothing), so a sale can refer to a customer created earlier in the queue. Pushes of one terminal are serialized, terminals run in parallel |
| Isolation | Each operation is its own transaction: one that is rejected or conflicts never rolls back or blocks the others |
| Results | `200 { "results": [ { "op_id", "status", "document_id", "server_ticket_number", "conflict_id", "error": { "code", "detail" } } ] }`, in the order sent |
| `APPLIED` | Applied; `document_id` is the sale, customer or movement id |
| `CONFLICT` | Applied **and** a conflict is open in the inbox (`conflict_id`); the terminal keeps the document as it is |
| `DUPLICATE` | Already processed; the result of the first time is repeated |
| `REJECTED` | Not applicable, with an `error.code`; it is stored and never retried (except `OPERATION_FAILED`, see below). Show it to the cashier or an administrator. `OP_ID_CONFLICT` (an `op_id` that another terminal already used) is not stored and returns nothing of the other terminal |

Operation types (any other is `REJECTED UNKNOWN_OPERATION`):

* `customer.created_offline`: `{ "customer": { "id", "name", "document_type", "document_number", "phone", "email" } }` with the rules of customer creation
  (`REJECTED CUSTOMER_INVALID`). A customer with the same document as an existing one is **not** created: the server aliases the client id to the existing
  customer, and later operations that mention the client id resolve through the alias. One that only shares the phone is created without it and opens a
  `CUSTOMER_DUPLICATE` conflict.
* `cash.movement_offline`: `{ "movement": { "id", "cash_session_id", "type": "CASH_IN" | "CASH_OUT", "amount", "reason", "note", "user_id" } }`.
* `sale.completed_offline`: one atomic document with the sale and its payments: `{ "sale": { "id", "cash_session_id", "cashier_id", "customer_id",
  "ticket_number", "ticket_block_id", "catalog_snapshot_version", "lines": [ { "id", "variant_id", "quantity", "unit_price", "price_overridden",
  "discount_type", "discount_value", "gross_amount", "discount_amount", "document_discount_share", "net_amount", "tax_amount", "total", "taxes": [ ],
  "modifiers": [ ] } ], "document_discount", "coupon_code", "totals": { "subtotal", "discount_total", "tax_total", "total", "rounding_adjustment" },
  "payments": [ { "id", "method_id", "amount", "tendered", "reference", "card_brand", "last4" } ] } }`. Money is a string with 4 decimals and quantities a
  string with 3, as everywhere else.

Error codes of a `REJECTED` result: `UNKNOWN_OPERATION`, `SALE_INVALID` (the `detail` says what is wrong), `TICKET_NUMBER_INVALID`,
`CASH_SESSION_INVALID` (the session does not exist or belongs to another register), `CUSTOMER_INVALID`, `SENSITIVE_DATA_REJECTED`, `OP_ID_CONFLICT`, and `OPERATION_FAILED` (an unexpected server error). Unlike the others, `OPERATION_FAILED` is **not stored**: it says nothing about the document, so the terminal
keeps the operation and sends it again later with the same `op_id`. It is also the answer when a definitive rejection could not be recorded, and for a sale whose customer
was created by an operation of the same batch that failed that way (the sale waits for it; a customer that never existed still gives `CUSTOMER_MISSING`).

**What the server does with a sale.** It stores the document as the terminal charged and printed it (see the rules below), deducts the stock with
`offline_origin` (a sale made offline is never refused for lack of stock: if it leaves the stock negative a stock discrepancy opens, INV-02), consumes the
stock of the modifiers as an online sale does, credits the loyalty points of the charged total, books the payments in the cash session and publishes
`sale.completed` with `offline_origin: true`. `issued_at` is the `client_created_at` of the operation; `completed_at` is when the server applied it.
If the cash session was already **closed**, the sale or movement is applied anyway with `late_sync = true`, the session recalculates its expected cash and
difference (the original difference stays in `difference_before_late_sync`) and a `cash.session.late_sync` audit entry and `cash.session_late_synced`
event are produced. Operations whose `client_created_at` is more than 72 hours old are applied and raise `sync.stale_operations_received`, the alert to
the administrator.

**Clock skew.** The heartbeat (`POST /terminals/current/heartbeat` with `client_time`) lets the server measure `clock_skew_ms = client_time - server time`
and answers it. When its absolute value is above **5 minutes**, the server corrects `issued_at` to `client_created_at - clock_skew_ms` and stores the skew
in the sale (`clock_skew_ms`); at 5 minutes or less it trusts the clock of the device. The terminal should send heartbeats with `client_time`,
`pending_operations` and `oldest_pending_at` (the oldest operation still in the queue) whenever it is online, and can show the skew to the cashier.

### Rules for the client

1. **The client document is authoritative.** A sale is charged and printed before it reaches the server, so the server stores the lines, taxes and totals
   the terminal sent. It checks that the document is internally consistent (each line's arithmetic and the totals with the currency's `minor_units`,
   payments that add up to exactly the total plus the rounding adjustment (the amount of a payment excludes the change), a `rounding_adjustment` that is
   zero unless a payment is in cash and, when it is, smaller than the total, `offline_allowed` payment methods, existing variants and an
   existing cashier) and answers `REJECTED SALE_INVALID` if not. A cash sale was charged under the settings of the bundle: if the cash rounding adjustment differs from the
   one the rule of the business gives now (the increment changed after the bundle was issued) the sale is applied as charged and the same `TOTALS_MISMATCH` conflict that
   reports the totals carries the expected `rounding_adjustment` in its `server_version`. Free text (notes, names, references) is checked for card numbers like any other request:
   a document that carries one is `REJECTED SENSITIVE_DATA_REJECTED` and nothing of it is stored. A variant that was archived since still counts as existing. Then it recomputes the totals with its own engine and the taxes valid at `issued_at`;
   if the total differs the sale is applied anyway and a `TOTALS_MISMATCH` conflict is opened for a person to review. The client therefore must compute
   totals exactly like the server: see the golden cases below.
2. **Only the methods with `offline_allowed`** may take a payment offline. `STORE_CREDIT` and the methods of a gateway plugin may not.
3. **Deferred operations are not allowed offline**: voids, closing a cash session, editing the catalog or other master data, redeeming loyalty points,
   selling on credit (`STORE_CREDIT`) and starting a layaway all need up-to-date balances and are disabled until the connection returns. Coupons can be
   applied (the server cannot know a code was used up elsewhere: that is the `COUPON_OVERUSE` conflict).
4. **Use the bundle, not memory.** Do not sell after `expires_at`; fetch a new bundle when the pull says `bundle_changed`. Sell with the catalog the terminal
   has and send its `catalog_snapshot_version` in each sale (the `catalog_version` of the last catalog snapshot or pull it applied).
5. **Generate every id on the device** (UUID v7): sales, lines, payments, customers, movements and operations. Never reuse an `op_id` for another content.
6. **Keep the order**: queue the operations in the order they happened and push them in that order; resend the whole batch after any failure. The server
   applies a batch ordered by the millisecond timestamp of each `op_id` (a UUID v7), not by the order of the body, so generate each `op_id` **when the operation is
   queued**, never when the queue is sent: the order of the timestamps is then the order of the queue. Within the same millisecond the order of the body decides, so
   put operations that depend on each other (a customer and its first sale) in the order they happened. The results stay in the order of the body.
7. **Send heartbeats** with the clock and the queue so reports can warn about unsynchronized data (below).
8. **The cashier of a pushed sale is provenance.** The server only checks that the user exists, so `GET /sales` does not use it to scope a cashier
   without broad visibility: such a cashier sees the pushed sales of the cash sessions he opened (`sync_applied` marks a sale that came through the push).

### Pull

`GET /api/v1/sync/pull?since=<cursor>` (header `X-Device-Token`) answers `{ "catalog": { "changed": [ ], "deleted": [ ], "catalog_version" }, "customers": [ ],
"bundle_changed": false, "next_cursor": "...", "has_more": false }`. Start without `since`, store `next_cursor` and repeat with it while `has_more` is true.
The cursor is opaque (a cursor the server did not issue is `400 VALIDATION_FAILED`). `bundle_changed` is true when users, permissions, PINs, payment
methods or the business settings changed since the cursor: fetch the bundle again. `GET /pos/catalog-snapshot?since=` stays available and now also
returns `catalog_version`.

**Watermark.** `updated_at` is stamped by the application inside the transaction that writes the row, so a row that commits late can carry an earlier timestamp than rows
the terminal already received and a plain cursor would skip it. The pull therefore only serves rows stamped before a watermark: the earlier of the instant of the pull
and the start of the oldest transaction in flight that already holds a transaction id (`pg_stat_activity.xact_start` where `backend_xid IS NOT NULL`, the writers), minus
`Sync__PullSafetyLagSeconds` (default 5). A writer stamps its rows at or after its own start, so a row of a transaction that has not committed is never passed by a cursor;
it arrives on the pull that follows its commit. The lag is only the margin for the clock skew between the application, which stamps the rows, and the database, which
dates the transactions. The same watermark bounds the catalog and the customers of the pull; `GET /pos/catalog-snapshot` is not affected. The database role of the
application sees the transaction id and start of the sessions of its own role, which are the ones that write; a writer of another role (for example a manual session
as the owner) is invisible to it and only the lag covers it. A long transaction holds the watermark back, so changes appear in the pull after it ends.

### Conflicts inbox

No conflict blocks the queue or loses a sale. Each case has a fixed policy:

| Case | What the server does | `kind` |
| --- | --- | --- |
| Sale with insufficient stock | Applied; stock discrepancy (INV-02) | none |
| Sale with an archived product or a price different from the catalog | Applied with the data of the terminal; the `catalog_snapshot_version` is kept | none |
| Sale whose total differs from the server's recalculation | Applied with the terminal's document | `TOTALS_MISMATCH` |
| Sale with a customer that does not exist | Applied without customer | `CUSTOMER_MISSING` |
| Coupon with no uses left | Applied (it was already charged); the use counts even above the maximum | `COUPON_OVERUSE` |
| Customer with the same document as an existing one | Merged automatically: not created, the id is aliased | none |
| Customer that only shares the phone | Created without the phone (it is unique); the phone stays in the client version | `CUSTOMER_DUPLICATE` |
| Cash movement or sale in a closed session | Applied with `late_sync` | none |

`GET /sync/conflicts` (permission `sync.conflicts.resolve`; filters `status`, `kind`, `terminal_id`) lists them newest first with `overdue: true` for an `OPEN`
one older than 48 hours (the dashboard counts them in `sync_conflicts_overdue`); `GET /sync/conflicts/{id}` returns the `client_version` and `server_version`
and an `ETag`. `POST /sync/conflicts/{id}/resolve` with `If-Match` and `{ "resolution", "merge_target_id", "note" }` (the note is required, 500 characters at most)
accepts, by kind:

| Kind | Resolutions | Effect |
| --- | --- | --- |
| `TOTALS_MISMATCH`, `COUPON_OVERUSE`, `CUSTOMER_MISSING` | `KEEP_CLIENT`, `DISCARD` | Only closes the conflict with the note: the sale is already applied, and any correction is a normal void or adjustment |
| `CUSTOMER_DUPLICATE` | `MERGE` | Declares both customers the same person. Also needs `customers.update` (`403` otherwise), with a `merge_target_id` chosen by the caller or the default one: a phone or e-mail typed by the terminal does not prove the existing customer is the same person. Moves the sales of the customer created offline to `merge_target_id` (by default the existing one while the conflict is not redacted; once it is redacted (`pii_redacted_at`) there is no default and `merge_target_id` is required, `400 VALIDATION_FAILED` otherwise), leaves an alias and archives the duplicate (status `ARCHIVED`); `409 MERGE_NOT_ALLOWED` when the duplicate has any store-credit entry (not only a balance) or loyalty-ledger entry. The aliases that pointed at the duplicate are pointed at the target in the same transaction, and a push that is still writing a sale for the duplicate either finishes first or lands on the target. An archived customer takes no new sale (`400`), store-credit charge or loyalty earn or redeem |
| `CUSTOMER_DUPLICATE` | `KEEP_CLIENT` | Gives the customer the phone if it is free (`409 PHONE_TAKEN` otherwise); refused with `RESOLUTION_NOT_ALLOWED` once the conflict was redacted (personal data removed) when the phone was the withheld field or when the redaction did not record that the terminal sent none (`had_phone` in `client_version`) |
| `CUSTOMER_DUPLICATE` | `KEEP_SERVER` | Leaves the customer without the phone |

Once the redaction of this version has run (`pii_redacted_at`), do not let 0.6.x instances serve the resolution: they read the null phone of a redacted
`client_version` as missing and can close a `KEEP_CLIENT` without assigning it. During a rolling upgrade or after a rollback, route it only to upgraded
instances, or suspend it until all of them run this version. Routing `POST /customers/{id}/anonymize` to upgraded API instances is not enough: the redaction and the cascade
run in the Worker from the outbox, and a 0.6.x Worker dispatches `CustomerAnonymized` without them (the event is then consumed and lost for the cleanup). Switch
between 0.6.x and this version, in either direction, in this order: (a) stop new `POST /customers/{id}/anonymize` requests. On a rollback, fence the job `sync.archived-contact-release` too, which also publishes `customer.anonymized` when it anonymizes an archived duplicate: set `sync.sync_settings.archived_contact_released_at` with `INSERT INTO sync.sync_settings AS s (id, ticket_block_size, conflict_pii_retention_days, created_at, updated_at, version, archived_contact_released_at) VALUES (1, 200, 90, now(), now(), 1, now()) ON CONFLICT (id) DO UPDATE SET archived_contact_released_at = COALESCE(s.archived_contact_released_at, now());` (it creates the settings row if it is missing and keeps the other values) and restart the upgraded Workers so no run is left in progress (after a later upgrade, rerun it with `UPDATE sync.sync_settings SET archived_contact_released_at = NULL WHERE id = 1;`); (b) wait for the ones in flight to finish;
(c) check that `SELECT count(*) FROM platform.outbox WHERE type = 'customer.anonymized' AND dispatched_at IS NULL` is 0 with only upgraded Workers running (upgrade: stop
every 0.6.x Worker first and let an upgraded Worker dispatch the pending events; rollback: let the upgraded Workers drain before any 0.6.x Worker starts). An event that used up `Outbox__MaxAttempts` is never picked again, so the count cannot reach 0 by waiting: with only upgraded Workers running, read its `last_error`, fix the cause, requeue it with `UPDATE platform.outbox SET attempts = 0, next_attempt_at = NULL WHERE type = 'customer.anonymized' AND dispatched_at IS NULL` (the redaction and the cascade are idempotent) and check the count again; do not switch while it is not 0; (d) only then
switch the Workers and resume the requests. No 0.6.x Worker may run after an anonymization of this version commits. After a rollback, 0.6.x accepts `POST /customers/{id}/anonymize` on an archived (merged) customer again, but that does not complete the erasure: the document, phone or e-mail that a merge or the release job moved are on the survivor, still active; and a 0.6.x Worker does not redact the copies in `CUSTOMER_DUPLICATE` conflicts, so that personal data stays until a later upgrade and the rerun of `sync.archived-contact-release` described above (the daily retention job does not touch open conflicts). Under 0.6.x serve only the erasure of a merged customer that is the same person as its final survivor: find that survivor in `platform.audit_log` (the `customers.customer.merged` and `customers.customer.archived_contact_released` entries of the archived id (`entity_id`) hold `merged_into`; follow it hop by hop while the customer it names is ARCHIVED) and anonymize it, never an archived customer of the chain: anonymizing an archived intermediate under 0.6.x does not redact the open `CUSTOMER_DUPLICATE` copies that reference the other archived customers of the chain (under 0.6.x they stay), and the rerun of the job after a later upgrade does not anonymize the active survivor: it redacts those copies and anonymizes the archived customers merged into the anonymized intermediate, but contact already on the active survivor stays there. Defer every other erasure of a merged customer (a wrong merge, or contact that a 0.6.x merge left on an archived intermediate, which 0.6.x cannot edit) until this version runs again and `sync.archived-contact-release` has rerun. Then, for a wrong merge, trace each field from the archived customer: it leaves an archived customer only through an entry of it that lists the field in `moved_fields`, a `customers.customer.merged` or a `customers.customer.archived_contact_released` one (a `merged` entry written by 0.6.x has no `moved_fields` and moved nothing; the contact stayed until the release entry moved it), and goes to that entry's `merged_into`; keep following from there while that customer is ARCHIVED (it may have been merged again after the release), until the current survivor. The field reached it only if every hop lists it. The audit keeps field names, not values: read the survivor (`GET /customers/{survivor}`), check that no `customers.customer.updated` lists the field in `changed_fields` on any customer of the path after the field reached it (each intermediate and the survivor) and confirm the value of that read is the one of the archived customer (with the person or another record); if anything changed or cannot be confirmed, leave it. Clear it with `PATCH /customers/{survivor}` (the field sent as `null`, and `document_type` together with `document_number`, which are cleared as a pair) and the `ETag` of that same read in `If-Match`, never a fresher one; on `412` repeat the audit and value checks on a new read. That `PATCH` is not an anonymization: the `CUSTOMER_DUPLICATE` copies of the wrongly merged customer are not redacted by it, and the open ones keep them until they are resolved and the retention period passes. The one-shot job `sync.archived-contact-release` also
redacts the conflicts of the customers anonymized before this version, whose redaction never ran, and follows chains of merges until their end (no hop limit; a cycle or a
fork leaves the record untouched and the job unmarked). Anonymizing an archived
customer is `409 INVALID_STATE` in this version (anonymize the customer it was merged into: the archived duplicates are anonymized with it). A merge leaves an alias
of the duplicate's id that already points at another customer (an offline document match) as it is.

Any other combination is `422 RESOLUTION_NOT_ALLOWED` and a resolved conflict is `409 CONFLICT_ALREADY_RESOLVED`. Each resolution is audited
(`sync.conflict.resolved`, with before and after) and published as `sync.conflict_resolved`; a new conflict publishes `sync.conflict_detected`.

### Multiple branches, sync status and `incomplete`

The reports of sales, payments, margin and inventory valuation and the dashboard accept `branch_id` repeated (`?branch_id=a&branch_id=b`) or `branch_id=all`; with
none they cover every branch the caller can see, and a branch outside the caller's scope is `403`. The `branch` dimension gives the subtotal of each one.
The facts of a sale made offline use the day of `issued_at`, not the day it was synchronized, so a late sale adds to its own day and that day's report
changes when it arrives. The facts of a day are written under a shared advisory lock of that day and a rebuild (the nightly verification) reads and replaces
a range under the exclusive one, so a late sale projected during a rebuild of its day waits for it instead of being deleted by it.

`GET /api/v1/branches/sync-status` (`reports.sales.read`) answers per branch `last_sync_at` (the oldest `last_seen_at` of its active terminals),
`pending_operations` (the sum reported in the heartbeats), `oldest_pending_at` and the terminals with those figures. A report whose period includes
the `oldest_pending_at` of some active terminal in scope also carries `incomplete: [ { branch_id, terminal_id, pending_operations, oldest_pending_at } ]`
(an empty array when nothing is pending); the CSV and PDF exports include the same list as a note, because the figures may still grow.

### Golden cases for the totals engine

The client must compute exactly the totals of the server (POS-04). `samples/pricing-golden/pricing-cases.json` is the file the server's engine is tested
against: `engine_version` and 295 cases, each with the inputs (`currency`, `minor_units`, `rounding_mode`, `prices_include_tax`, `document_discount`,
`cash_rounding_increment`, `lines` with `unit_price`, `quantity`, `discountable`, `discount` and `taxes`) and the expected `subtotal`, `discount_total`,
`tax_total`, `total`, per-line amounts, the tax `breakdown` and the cash rounding adjustment. Every number is a string, so no case depends on a floating
point parse; implement the arithmetic with decimals. The file is a byte-for-byte copy of `tests/OpenPos.Modules.Sales.Tests/Pricing/pricing-cases.json`,
and the test `ExportedCopyForTheClients_IsIdenticalToTheGoldenFile` fails when they differ; after changing the engine or the generator, refresh both with
`OPENPOS_REGENERATE_GOLDEN=1 dotnet test --project tests/OpenPos.Modules.Sales.Tests`. A change of `engine_version` means the clients must update their engine.

## Health checks

| Endpoint | Checks | Used by |
| --- | --- | --- |
| `GET /health/live` | The process answers (no dependencies) | Liveness probes |
| `GET /health/ready` | PostgreSQL answers `SELECT 1` and no module has pending migrations | The `api` healthcheck of `docker-compose.yml` and monitoring |

Both answer `{ "status": "Healthy", "checks": { ... } }`: `200` when healthy (or degraded) and `503` when unhealthy (`database unreachable`,
`pending migrations`). They are public, are not rate limited, bypass the setup gate and stay reachable during a restore.
The compose healthcheck of `api` requests `/health/ready` with a raw HTTP request over bash `/dev/tcp` (the aspnet image has no `curl`)
every 10 seconds, so the `worker` only starts when the API is ready.

## Configuration

Everything is configured with `appsettings.json` and environment variables (double underscore for nesting, for example `Jwt__SigningKey`):

| Variable | Purpose |
| --- | --- |
| `ConnectionStrings__Default` | PostgreSQL connection string used by the application (required) |
| `ConnectionStrings__Migrations` | Optional connection string of the database owner (DDL rights): used by `pos migrate` and by the restore of a backup, never for normal requests |
| `Database__AppRolePassword` | When set, the migrator gives the `openpos_app` role this password (it becomes a login role). The compose `migrate` job sets it from `OPENPOS_APP_PASSWORD` |
| `Database__MigrateOnStartup` | `true` by default for the API and the worker; the compose file sets `false` for both because the `migrate` job does it |
| `Jwt__SigningKey` | HS256 signing key, 32+ characters (required) |
| `Jwt__Issuer`, `Jwt__Audience`, `Jwt__AccessTokenMinutes` | Token settings (defaults `openpos`, `openpos`, 15) |
| `Assets__Path` | Folder of the asset store (logo, pictures, import files, exports); default `assets`, compose: the `assets` volume at `/data/assets` |
| `Cors__AllowedOrigins__0` ... | Allowed browser origins (no origin is allowed when the list is empty) |
| `RateLimiting__PublicPerMinute`, `RateLimiting__ApiKeyPerMinute` | Per-IP limit of public endpoints (120) and per-API-key limit (600) |
| `RateLimiting__Store` | `Postgres` (default): counters in `platform.rate_limit_counters`, shared by every API replica; `Memory`: per process (single replica) |
| `Backups__EncryptionKey` | AES-256 key of the backups, base64 of 32 bytes (`openssl rand -base64 32`). Never stored in the database; without it backups refuse to run |
| `Backups__Path` | Backup folder, default `backups` (compose: the `backups` volume at `/data/backups`) |
| `Backups__RestartAfterRestore` | Stops the API 2 seconds after a restore through the API so the orchestrator restarts it (default `false`) |
| `Audit__RetentionYears`, `Audit__ArchiveSigningKey` | Audit retention (5 years) and the HMAC-SHA256 key that signs archived months |
| `Outbox__BatchSize`, `Outbox__MaxAttempts`, `Outbox__PollInterval`, `Outbox__BaseRetryDelay`, `Outbox__MaxRetryDelay` | Worker outbox dispatch: 50 events per pass, 10 attempts, 1 s poll, backoff from 5 s up to 5 min |
| `Security__PasswordHashing__MemoryKiB`, `__Iterations`, `__Parallelism` | Argon2id cost (19456 KiB, 2, 1) |
| `Reporting__SyncExportMaxRows`, `Reporting__VerificationDays` | Rows above which an export becomes an asynchronous job (10,000) and the days checked by the facts verification job (3) |
| `Integrations__SecretsKey` | AES-256 key (base64 of 32 bytes) that encrypts webhook and plugin secrets. Never stored in the database; without it secrets cannot be created and deliveries wait (see [Webhooks](#webhooks)) |
| `Integrations__AllowPrivateNetworks`, `Integrations__AllowInsecureHttp` | Let outbound calls reach private networks (default `false`) and accept `http://` URLs (Development only) |
| `Integrations__Plugins__DefaultRegistry__Name`, `__Url`, `__TrustedKeys__0` | Optional plugin registry source seeded at startup |
| `Sync__PullSafetyLagSeconds` | Safety margin, in seconds, subtracted from the pull watermark (the earlier of now and the start of the oldest writing transaction), for the clock skew between the application and the database (5). It is not what makes the pull safe |
| `Sync__MaxConcurrentPushes`, `Sync__PushQueueTimeoutSeconds`, `Sync__BatchLockTimeoutSeconds` | Pushes processed at once per instance (16; each holds a connection for the terminal lock and leases another per operation, so keep twice this value well below the Npgsql `Maximum Pool Size`, 100 by default), seconds a push waits for a slot (10) and for the lock of its terminal (30) before `503 SYNC_BUSY` |
| `Sync__BundleSigningKey` | ECDSA P-256 private key in PEM that signs the offline bundles. Newlines may be written as `\n` so it fits an environment variable. Never stored in the database; without it terminals cannot get a bundle (`503`) and `GET /sync/bundle-key` answers `503` (see [Offline and sync](#offline-and-sync)) |
| `Catalog__ScaleBarcodes__*` | Scale (weighted) barcode layout: `Enabled`, `ItemLength`, `ValueLength`, `ValidateCheckDigit` and the list of `Prefixes` |
| `Serilog__MinimumLevel__Default` | Log level |

`docker-compose.yml` reads these variables from `.env` (see `.env.example`, which documents each one):

| Variable | Used for |
| --- | --- |
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | Database name, owner role and its password (required); used by `db`, `migrate` and the restore |
| `OPENPOS_APP_PASSWORD` | Password of the restricted `openpos_app` login role the `api` and `worker` run as (required, different from the owner's) |
| `JWT_SIGNING_KEY` | `Jwt__SigningKey` (required; rotating it invalidates every access token) |
| `BACKUPS__ENCRYPTIONKEY`, `AUDIT__ARCHIVESIGNINGKEY` | `Backups__EncryptionKey` and `Audit__ArchiveSigningKey` (optional for compose to start, but see [Secrets](#secrets)) |
| `INTEGRATIONS__SECRETSKEY`, `INTEGRATIONS__ALLOWPRIVATENETWORKS` | `Integrations__SecretsKey` and `Integrations__AllowPrivateNetworks` (see [Webhooks](#webhooks)) |
| `SYNC__BUNDLESIGNINGKEY` | `Sync__BundleSigningKey` (the `api` service; see [Offline and sync](#offline-and-sync)) |
| `API_PORT`, `CORS_ORIGIN_0`, `LOG_LEVEL` | Published port (8080), allowed origin, log level |
| `OPENPOS_VERSION`, `OPENPOS_API_IMAGE`, `OPENPOS_WORKER_IMAGE` | Image tag and names |

## Running with Docker

```bash
cp .env.example .env     # set the secrets, see below
docker compose up -d --build
```

### Secrets

Set these in `.env` before the first `docker compose up`. Generate each value; never reuse the placeholders of `.env.example`.

| Variable | What it is | Required | Generate with |
| --- | --- | --- | --- |
| `POSTGRES_PASSWORD` | Password of the database owner (`POSTGRES_USER`). Used only by the `migrate` job and by a restore | Yes: compose refuses to start | `openssl rand -hex 24` |
| `OPENPOS_APP_PASSWORD` | Password of the restricted `openpos_app` role the `api` and `worker` run as (see [Least-privilege database role](#least-privilege-database-role)). Must differ from the owner's | Yes: compose refuses to start | `openssl rand -hex 24` |
| `JWT_SIGNING_KEY` | HS256 key that signs and verifies access tokens. Anyone holding it can forge a token for any user | Yes: compose refuses to start; the API refuses a key under 32 bytes | `openssl rand -base64 48` |
| `BACKUPS__ENCRYPTIONKEY` | AES-256 key that encrypts every backup, base64 of exactly 32 bytes. Never stored in the database | Compose starts without it, but **backups (scheduled and manual) refuse to run** | `openssl rand -base64 32` |
| `AUDIT__ARCHIVESIGNINGKEY` | HMAC-SHA256 key that signs the archived audit months, at least 32 characters | Compose starts without it, but audit partitions are **not archived** (the worker logs a warning) | `openssl rand -base64 32` |
| `INTEGRATIONS__SECRETSKEY` | AES-256 key that encrypts webhook signing secrets and plugin settings, base64 of exactly 32 bytes. Never stored in the database | Compose starts without it, but **webhooks and plugins cannot be created or configured** and queued deliveries wait | `openssl rand -base64 32` |
| `SYNC__BUNDLESIGNINGKEY` | ECDSA P-256 private key (PEM, newlines as `\n`) that signs the offline bundles. Never stored in the database | Compose starts without it, but **terminals cannot get an offline bundle** (the API logs a warning) | `openssl ecparam -name prime256v1 -genkey -noout \| openssl pkcs8 -topk8 -nocrypt` (see `.env.example` for the one-line form) |

- The two database passwords go inside a connection string, so they must not contain `;` or `=`. `openssl rand -hex` never produces them; base64 output can (`=`), so do not use it for these two.
- Keep a copy of `BACKUPS__ENCRYPTIONKEY` outside the server (a password manager): without it no backup can be restored, and a backup always needs the key it was made with.
- Keep a copy of `INTEGRATIONS__SECRETSKEY` too: losing it makes the stored webhook secrets and plugin settings unreadable (rotate the secrets and re-enter the settings).
- Keep a copy of `SYNC__BUNDLESIGNINGKEY` too. Changing it is a key rotation: terminals pin the public key when they are paired and reject bundles signed with another one, so they must be paired again.
- Rotating `JWT_SIGNING_KEY` signs everyone out. Rotating `OPENPOS_APP_PASSWORD` is editing `.env` and running `docker compose up -d` again (`migrate` reapplies it).

| Service | What it does |
| --- | --- |
| `db` | PostgreSQL 17 (`postgres:17-alpine`) with a `pg_isready` healthcheck |
| `migrate` | One-shot job (`pos migrate`): connects as the database owner under a PostgreSQL advisory lock, applies the migrations of every module and gives the restricted `openpos_app` role its password |
| `api` | ASP.NET Core API on port 8080 as `openpos_app`; starts after `migrate` completed; healthcheck on `/health/ready`. Also ships the `pos` CLI under `/app/cli` |
| `worker` | Outbox dispatcher and scheduled jobs (backups, audit chain verification, audit archive and partitions, CSV imports, export jobs, draft purge, statistics verification, webhook delivery and its 30-day purge); starts when `api` is healthy |

| What | Where |
| --- | --- |
| API | `http://localhost:8080/api/v1` |
| Interactive docs (Scalar) | `http://localhost:8080/docs` |
| OpenAPI 3.1 document | `http://localhost:8080/api/v1/openapi.json` |
| Liveness / readiness | `/health/live`, `/health/ready` |

Data lives in the named volumes `db-data` (PostgreSQL), `assets` (logos, uploads, exports) and `backups`, the last two shared by `api` and `worker`.

### First run

Until the first-run wizard completes, every endpoint except `/api/v1/setup*`, `/api/v1/auth*`, `/health*`, `/docs*` and the OpenAPI
document answers `423 SETUP_REQUIRED`. `POST /api/v1/setup` (public, only while the installation is not configured) creates the business settings,
the administrator, the main branch, the register "Caja 1" and a default terminal in one transaction, and returns the device token of that terminal once.
`GET /api/v1/setup/status` tells whether it was done; `GET /api/v1/setup/currencies` lists the ISO 4217 currencies.

```bash
curl -sX POST localhost:8080/api/v1/setup -H 'content-type: application/json' -d '{
  "business": { "legal_name": "Mi Tienda SAS", "tax_id": "800197268-4", "country_code": "CO", "base_currency": "COP", "timezone": "America/Bogota" },
  "admin": { "username": "admin", "full_name": "Administrador", "password": "a-long-passphrase-of-your-own" }
}'
curl -sX POST localhost:8080/api/v1/auth/login -H 'content-type: application/json' -d '{"username":"admin","password":"a-long-passphrase-of-your-own"}'
```

Passwords need 10 to 128 characters, must not be in the embedded list of compromised passwords and must not contain the username or
the business name. Terminals are paired with `POST /api/v1/registers/{id}/pairing-codes` followed by `POST /api/v1/terminals/pair`.

## Versioning

The product version comes from git tags `vX.Y.Z` (MinVer); builds without a tag are `0.1.0-alpha.0.N+<sha>`. See
[GOVERNANCE.md](GOVERNANCE.md#releases) for how a release is cut. You can read the version of a running instance with:

- `GET /api/v1/system/version` (public, also available before setup and during maintenance): `{ "version", "commit", "api_version" }`.
  The same version is the `info.version` of the OpenAPI document.
- `pos --version`, which prints the full version with the commit (`1.2.0+abc123`). Backups record it as `core_version`.

This is not the same as the other two "versions" of the project. The `v1` in `/api/v1` is the version of the HTTP contract and only
changes on breaking API changes (`api_version` in the response above). The `version` field and `ETag` of a resource count its
edits for optimistic concurrency (`If-Match`) and have nothing to do with the product release.

## Running locally

Needs the .NET SDK pinned in `global.json` and a PostgreSQL 17 (`appsettings.Development.json` points to `localhost:5432`, database, user and password `openpos`
/ `openpos-dev-only`):

```bash
docker run -d --name openpos-db -e POSTGRES_USER=openpos -e POSTGRES_PASSWORD=openpos-dev-only -e POSTGRES_DB=openpos \
  -p 5432:5432 postgres:17-alpine
dotnet tool restore
dotnet build OpenPos.slnx -warnaserror
dotnet run --project src/Hosts/OpenPos.Api         # migrates at startup; http://localhost:8080/docs
dotnet run --project src/Hosts/OpenPos.Worker      # outbox dispatch and scheduled jobs (needed for imports, exports, statistics)
dotnet run --project src/Hosts/OpenPos.Cli -- migrate     # CLI binary name: pos
```

In the Development environment the API signs tokens with the development key of `appsettings.Development.json` and allows the origins `http://localhost:3000` and `http://localhost:5173`.

## Backups, restore and full export

Generate the key once and keep a copy outside the server: `openssl rand -base64 32` goes into `BACKUPS__ENCRYPTIONKEY` of `.env`.
The worker takes a daily backup (03:00 business time by default; `PUT /api/v1/settings/backups`), keeps 7 daily / 4 weekly / 12 monthly
and flags `backup_overdue` on the dashboard after 48 hours without a successful one. Manual backups: `POST /api/v1/backups` or the CLI. The CLI
works without the API (it ships in the API image under `/app/cli`):

```bash
docker compose exec api dotnet /app/cli/pos.dll backup
docker compose exec api dotnet /app/cli/pos.dll restore --file /data/backups/openpos-....opbak --key "$BACKUPS__ENCRYPTIONKEY"
docker compose exec api dotnet /app/cli/pos.dll export-all --output /data/backups/export.zip --password "a long passphrase"
dotnet run --project src/Hosts/OpenPos.Cli -- backup      # from a source checkout: backup | restore --file --key [--yes] | export-all --output [--password] | import-full | migrate
```

`POST /api/v1/backups/{id}/restore` needs the administrator's password and the phrase `RESTAURAR`; during a restore the API answers
503 `MAINTENANCE_MODE` (health checks excepted). Restore connects with `ConnectionStrings__Migrations` when set (the hardened role cannot
truncate the audit log). `POST /api/v1/system/export-all` queues a ZIP of CSV files without secrets (optional AES-256-GCM password) that is
downloaded from `GET /api/v1/exports/{job_id}/download`.

### Moving to another installation (`pos import-full`)

An export-all bundle (the CLI command or the endpoint above) can be loaded into a **fresh** installation (no products, sales or customers, setup wizard
not completed; the command refuses otherwise with `IMPORT_TARGET_NOT_FRESH`). Start the new stack so that its database exists, but do not run the wizard:

```bash
docker compose exec api dotnet /app/cli/pos.dll import-full --file /data/backups/export.zip.enc --password "a long passphrase" \
  --admin-user owner --admin-password "a long administrator password" --yes
```

It migrates the database, validates the bundle before writing (format, core version not newer than this one, SHA-256, size and row count of every file,
CSV columns against the live tables), then loads every entity and the assets in one transaction with maintenance mode on. A bad file, a wrong password or a
tampered CSV changes nothing. Exports never contain secrets, so after an import: the administrator you passed is created (or taken over when the username
exists in the bundle) and works at once; **every other user must have the password reset** by an administrator (`POST /api/v1/users/{id}/reset-password`;
until then their login answers `401 PASSWORD_RESET_REQUIRED`), PINs are cleared, terminals must be paired again and API keys created again. The old audit
log is not imported (its hash chain cannot be rebuilt); the new installation's chain gets a `system.data.imported` entry and verifies. Restart the API and
the worker afterwards.

## Least-privilege database role

The initial migrations create a restricted role, `openpos_app`. It can `INSERT` and `SELECT` on `platform.audit_log` (no `UPDATE`,
`DELETE` or `TRUNCATE`) and has no `UPDATE` or `DELETE` on the append-only ledgers (`inventory.stock_movements`, `cash.cash_movements`,
`cash.cash_session_entries`); on `sales.payments` it can only update `status` and `updated_at`. A compromised application therefore cannot rewrite
history. **The compose file runs the API and the worker as this role by default**:

* `migrate` (one-shot, owner connection, `pos migrate`) applies the migrations and runs `ALTER ROLE openpos_app LOGIN PASSWORD ...`
  with `OPENPOS_APP_PASSWORD`, on every `docker compose up` (so rotating the password is editing `.env` and running `up -d` again).
* `api` and `worker` connect as `openpos_app` and do not migrate at startup.
* The `api` container also receives the owner connection as `ConnectionStrings__Migrations`, used only by the restore of a backup
  (it truncates and reloads tables). Remove that variable if you prefer to restore with the CLI from a one-off container.

Outside compose, create the login yourself: run `pos migrate` with `Database__AppRolePassword` set and the owner as
`ConnectionStrings__Default`, then run the application with `Username=openpos_app` (and `ConnectionStrings__Migrations` pointing at the owner).

## Tests

```bash
dotnet test --solution OpenPos.slnx                      # everything (the runner is Microsoft Testing Platform, see global.json)
dotnet test --project tests/OpenPos.SharedKernel.Tests   # one project
```

The integration tests start PostgreSQL 17 with Testcontainers, so they need Docker or podman. With **podman** (no Docker daemon),
point Testcontainers at the user socket and disable Ryuk (the resource reaper):

```bash
systemctl --user enable --now podman.socket
export DOCKER_HOST=unix:///run/user/$(id -u)/podman/podman.sock
export TESTCONTAINERS_RYUK_DISABLED=true
dotnet test --solution OpenPos.slnx
```

| Project | Container | Covers |
| --- | --- | --- |
| `OpenPos.SharedKernel.Tests` | no | Value objects, rounding, barcode check digits, Luhn and PAN redaction, phone normalization, error catalog |
| `OpenPos.Modules.<Module>.Tests` (Identity, Organization, Catalog, Inventory, Cash, Customers, Purchasing, Sales, Reporting, Platform, Integrations, Sync) | no | Domain and application rules of each module: policies, aggregates and state machines, the stock ledger, the expected-cash formula, the CSV import planner, backup retention and the encrypted file format, business-day cuts |
| `OpenPos.ArchitectureTests` | no | The dependency rules above, endpoint access metadata, card-data names, sealed handlers, audited sensitive permissions, event payloads |
| `OpenPos.IntegrationTests` | yes | The real API host over PostgreSQL: dispatcher pipeline, idempotency, outbox/inbox, audit chain, Problem Details, authorization, least-privilege role, setup, auth, catalog, inventory, cash, sales, reporting, offline sync (idempotency properties, ordering, clock skew, conflicts, and a load test of 10 terminals pushing 500 sales each: about 5,000 sales in 20 seconds), backups and restore, OpenAPI coverage, rate limiting |

**Pricing golden cases.** `tests/OpenPos.Modules.Sales.Tests/Pricing/pricing-cases.json` holds 295 cases of the totals engine (hand-written
from the specification plus generated ones computed by an independent exact-fraction reference), run next to random property tests; the ESC/POS receipts have
byte-exact snapshots. Regenerate them after changing the generator with `OPENPOS_REGENERATE_GOLDEN=1 dotnet test --project tests/OpenPos.Modules.Sales.Tests`.
`samples/pricing-golden/pricing-cases.json` is a byte-for-byte copy of that file for client implementations (see [Offline and sync](#offline-and-sync)); a test fails when the two differ, and the regeneration command above refreshes both.
The integration host runs as the restricted `openpos_app` role, like the compose file. [tests/README.md](tests/README.md) documents the fixtures and helpers.

## Benchmarks

`tests/OpenPos.Benchmarks` (BenchmarkDotNet, not a test project, so `dotnet test` skips it) starts a PostgreSQL container, boots the API in process, runs the
setup wizard, seeds 50,000 products with one variant and one barcode each (so the search indexes are populated), pairs a terminal and creates a cashier with a
PIN. Each request is measured on its own and the p95 is compared with the targets of the spec:

| Benchmark | Target (p95) |
| --- | --- |
| `POST /auth/login` (password) and `POST /auth/pin-login` (paired terminal) | under 2 s |
| `GET /pos/search` (name substring and accented query) | under 150 ms |
| `GET /pos/lookup` (exact barcode and SKU) | under 50 ms |

POS search (`GET /pos/search`) is accent and case insensitive and matches SKU prefixes, word prefixes of the name and brand (`te` finds `Té verde`) and, from
three characters on, substrings inside a name (`che` finds `Leche`). A query of one or two characters uses only the indexed prefix matches, because the
trigram index cannot serve it.

```bash
# Under podman (rootless) the container runtime needs these two variables; with Docker they are not needed.
export DOCKER_HOST=unix:///run/user/1000/podman/podman.sock TESTCONTAINERS_RYUK_DISABLED=true
dotnet run -c Release --project tests/OpenPos.Benchmarks
```

It takes about two minutes and prints the BenchmarkDotNet table (with `P95` and `Max` columns) followed by a p95 versus target summary; the exit code is 1 when a
target is missed. Results go to `BenchmarkDotNet.Artifacts/` (ignored by git).

## Migrations

Every module has its own `DbContext` and migrations history in its schema. Migrations run at startup when `Database:MigrateOnStartup` is `true`
(the default for a local run) or, in compose, in the one-shot `migrate` job (`pos migrate`). In both cases `MigrationRunner` takes a PostgreSQL
advisory lock, so concurrent replicas never migrate at once, applies the modules in order (Platform, Organization, Identity, Catalog, Inventory, Cash,
Customers, Purchasing, Sales, Reporting, Integrations) and sets the `openpos_app` password when `Database:AppRolePassword` is given. `/health/ready` is unhealthy while a migration is pending.

Create a migration from the repository root (needs `dotnet tool restore`, which installs the pinned `dotnet-ef`). The module's Infrastructure project is also the startup project, and each one has a design-time factory:

```bash
dotnet ef migrations add <Name> \
  --project src/Modules/Sales/OpenPos.Modules.Sales.Infrastructure \
  --startup-project src/Modules/Sales/OpenPos.Modules.Sales.Infrastructure \
  --context SalesDbContext \
  --output-dir Persistence/Migrations
```

Replace `Sales` with the module (`Platform`, `Organization`, `Identity`, `Catalog`, `Inventory`, `Cash`, `Customers`, `Purchasing`, `Sales`, `Reporting` or `Integrations`) and `SalesDbContext` with its context.

## Code style

* **GlobalUsings**: every project has one `GlobalUsings.cs` with all its `global using` directives; no other `.cs` file contains a `using`
  (EF-generated `Migrations/` excluded). `scripts/check-style.sh` and an architecture test enforce it.
* **XML docs**: every project under `src/` generates its documentation file and warnings are errors (`dotnet build OpenPos.slnx -warnaserror`), so each public, protected or
  internal type and member needs `<summary>` (plus `<param>`, `<returns>`, `<inheritdoc />` where they apply).
* **Tests**: xUnit `Assert.*` (no assertion library), names like `Method_Condition_ExpectedResult`, `public sealed` classes.
* **License header**: every `.cs` file starts with `// SPDX-License-Identifier: AGPL-3.0-or-later`. `scripts/check-spdx.sh` verifies it and `scripts/add-spdx.sh` adds it.
* Handlers, validators and module installers are `sealed`, records for commands, queries and DTOs, file-scoped namespaces.

```bash
dotnet tool restore
dotnet build OpenPos.slnx -warnaserror
scripts/check-style.sh
scripts/check-spdx.sh
```

## Community

[Contributing](CONTRIBUTING.md) · [Code of Conduct](CODE_OF_CONDUCT.md) · [Security policy](SECURITY.md) ·
[Governance](GOVERNANCE.md) · [License](LICENSE)
