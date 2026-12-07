# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.5.0] - 2026-12-07

Phase 2, integrations: event webhooks with signed deliveries, retries and a dead-letter queue, and out-of-process plugins installed from
signed registries.

Breaking changes: none in the HTTP API (every change is a new endpoint, permission use or error code). Migrations (forward-only, applied by `pos migrate`):
Integrations `Initial` (new `integrations` schema: webhook subscriptions, deliveries and attempts) and `Plugins` (plugins and registry sources), Identity
`PluginServiceAccounts` (widens the role code and username columns to hold `plugin:<id>`). The new `Integrations` module is registered in the API, the
worker and the CLI. API and worker must be upgraded together (the worker sends the deliveries).

### Added

- Event webhooks (API-02): `GET`/`POST /webhooks`, `GET`/`PATCH`/`DELETE /webhooks/{id}` (`If-Match`; logical delete), `POST /webhooks/{id}/rotate-secret`,
  `POST /webhooks/{id}/test` (synthetic `ping`), `GET /webhooks/{id}/deliveries` (with attempts), `POST /webhook-deliveries/{id}/redeliver` and
  `GET /events/types` (the catalog of every integration event type with its `schema_version`, plus `ping`), all under `integrations.webhooks.manage`.
  Subscriptions take an HTTPS `url`, up to 100 `event_types` (prefix wildcards such as `sale.*` and `*`) and at most 50 exist. The server generates the
  `whsec_` secret, shows it once and stores it encrypted (AES-256-GCM, `Integrations:SecretsKey`); rotation keeps the old secret signing for 24 hours
  (`X-POS-Signature: v1=<new>,v1=<old>`). Every request carries `X-POS-Event-Id`, `X-POS-Event-Type`, `X-POS-Delivery-Id`, `X-POS-Timestamp` and
  `X-POS-Signature: v1=<hex HMAC-SHA256(secret, timestamp + "." + body)>`; the README documents a reference example that a test verifies byte for byte.
  Deliveries are written in the transaction of the outbox dispatch (new `IOutboxEventObserver`, which sees every event, with or without a handler) and sent
  by the worker outside any transaction with a lease and `SKIP LOCKED`; success is any 2xx within 10 s, a failure gets up to 7 attempts (30 s, 2 min, 10 min,
  1 h, 6 h, 24 h, +/- 20 % jitter) and then `DEAD`, 50 consecutive failures suspend the subscription (audited, event `webhook.suspended`, pending deliveries wait
  until `PATCH status=ACTIVE`), delivery is ordered per entity and subscription through `entity_key`, and finished deliveries are purged after 30 days.
  The outbound HTTP client follows no redirects and refuses loopback, private, link-local, CGNAT, multicast and unspecified addresses when connecting
  (SSRF and DNS rebinding), unless `Integrations:AllowPrivateNetworks` is `true`. New `IIntegrationEventCatalog` in BuildingBlocks. Events `webhook.created`,
  `webhook.updated`, `webhook.deleted` and `webhook.suspended`; audit actions `integrations.webhook.*` (never the secret); error codes
  `WEBHOOK_URL_INVALID`, `UNKNOWN_EVENT_TYPE`, `WEBHOOK_NOT_ACTIVE`, `DELIVERY_IN_PROGRESS` and `SECRETS_KEY_NOT_CONFIGURED` (503). Migration: Integrations
  `Initial`.
- Plugins from signed registries (API-03): plugins are HTTP services deployed by the administrator, never loaded into the core. Registry sources
  (`/plugins/registry-sources`, an HTTPS JSON index plus trusted ECDSA P-256 public keys, each a single `PUBLIC KEY` PEM with nothing but whitespace around
  it; `Integrations:Plugins:DefaultRegistry` can seed one), `GET /plugins/registry`,
  `GET /plugins`, `GET /plugins/{id}`, `POST /plugins` (install), `POST /plugins/{id}/enable`, `/disable`, `/upgrade` and `/ping`, `DELETE /plugins/{id}?purge=`
  and `GET`/`PUT /plugins/{id}/settings`, all under `plugins.manage` (audited). The manifest `plugin.json` is verified byte for byte with ECDSA P-256 / SHA-256, its
  `core_compat` range against the running core, and the approved permissions must equal the requested ones; permissions that allow escalation are refused.
  Installing creates, in one transaction, the service account `plugin:<id>`, an immutable system role with exactly the approved permissions, an API key, a
  signing secret and the plugin's own webhook subscription (not editable through `/webhooks`); the `201` shows `api_key` and `signing_secret` once. Settings are
  validated against the manifest's JSON Schema (draft 2020-12, `JsonSchema.Net`), stored encrypted, and `x-secret` fields are never returned. `IPluginHookInvoker`
  (Integrations.Contracts) calls `POST {base_url}/pos/hooks/{contract}/{operation}` signed, with a 3 s timeout (blocking operations fail with
  `PLUGIN_HOOK_TIMEOUT` 504 or `PROVIDER_UNAVAILABLE` 503; five consecutive timeouts put the plugin in `ERROR`); this release ships the `Diagnostics.ping` contract only.
  Lifecycle calls (`installed`, `enabled`, `disabled`, `upgraded`, `uninstalled`, `settings_changed`) go to `{base_url}/pos/lifecycle`. New `IServiceAccountProvisioning`
  contract in Identity.Contracts. `samples/hello-plugin` is a working example with a test-signed manifest (its unauthenticated `GET /pos/received` is off unless
  `HelloPluginState.ExposeReceived` is set). Events `plugin.installed`, `plugin.enabled`,
  `plugin.disabled`, `plugin.upgraded`, `plugin.uninstalled` and `plugin.failed`; audit actions `integrations.plugin.*` and `integrations.plugin_source.*`; error codes
  `PLUGIN_SIGNATURE_INVALID`, `PLUGIN_SETTINGS_INVALID`, `PLUGIN_INCOMPATIBLE`, `PLUGIN_ALREADY_INSTALLED`, `PLUGIN_OWNED`, `PLUGIN_PERMISSION_DENIED`, `PLUGIN_HOOK_TIMEOUT`
  and `PROVIDER_UNAVAILABLE`. Migrations: Integrations `Plugins`, Identity `PluginServiceAccounts`.
- Permissions: `integrations.webhooks.manage` and `plugins.manage` (both already in the Annex A catalog and granted to the administrator role; `plugins.manage` is sensitive) now guard the new endpoints.
- Configuration: `Integrations__SecretsKey` (base64 of 32 bytes, also `INTEGRATIONS__SECRETSKEY` in `.env`), `Integrations__AllowPrivateNetworks`,
  `Integrations__AllowInsecureHttp` (Development only) and `Integrations__Plugins__DefaultRegistry__*`. Error titles in Spanish and English for every new code.

### Upgrade notes

- Webhooks and plugins need `Integrations__SecretsKey` (`openssl rand -base64 32`). Without it the API starts and logs a warning, creating or rotating secrets and
  saving plugin settings answer `503 SECRETS_KEY_NOT_CONFIGURED`, and queued deliveries wait without using retries. Keep a copy outside the server: the secrets are
  unreadable without it.
- No plugin registry is configured by default; add one with `POST /plugins/registry-sources` (or `Integrations__Plugins__DefaultRegistry__*`).
  `pos migrate` seeds the default registry only when its URL is not registered yet, and only with the whole key set: if any configured key is not a single
  P-256 `PUBLIC KEY` PEM it seeds nothing and logs an error (the migration still succeeds). Later changes to the configured keys do not update a seeded
  registry; to change them, delete the source (`DELETE /plugins/registry-sources/{id}`, while no installed plugin comes from it) and run `pos migrate` again,
  or add another source. A new source only serves new installs: an installed plugin keeps the source it was installed from and its upgrades are verified
  only against that source's keys, so using the keys of the new source means uninstalling the plugin and installing it again from there. Uninstalling
  deletes the plugin's webhook subscription and cancels its unfinished deliveries, which cannot be redelivered: those events are lost for the plugin, and
  so are the events raised until it is installed again (the new subscription only receives later events).
- Receivers on a private network (on-premise) need `Integrations__AllowPrivateNetworks=true`; by default they are refused.

## [0.4.0] - 2026-12-05

Phase 2, customers and payments: customer credit accounts ("fiado"), layaway with partial payments and stock reservation, and loyalty points with
coupons.

Breaking changes: none in the HTTP API endpoints (every response change is an added field), with one exception for clients that render receipts: the receipt
document `ticket_number` can now be null (a layaway has none until it completes). Migrations (forward-only, applied by `pos migrate`): Customers
`CustomerCreditAccounts`, `LoyaltyPoints`, `LedgerSequence` and `LoyaltyZeroReversal`, Cash `CustomerCreditPaymentEntry`, Sales
`ReceiptCreditBalanceLine`, `LayawayPartialPayments` and `LoyaltyAndCoupons` (each also adds its block to the default 58 and 80 mm receipt templates,
edited or not, when the block it anchors to is still there and its own block is not), Inventory `StockReservations`. See Upgrade notes before rolling back.

### Added

- Customer credit accounts, "fiado" (CLI-04): `credit_enabled` and `credit_limit` per customer (`PUT /customers/{id}/credit`, new permission-gated and
  audited with the previous value), the append-only `customer_credit_entries` ledger (`CHARGE`, `PAYMENT`, `REVERSAL`, `ADJUSTMENT`), manual
  adjustments with a reason (`POST /customers/{id}/credit/adjustments`, `customers.credit.manage`), payments received in the open cash session
  (`POST /customers/{id}/credit/payments`, `Idempotency-Key`, `CREDIT_OVERPAYMENT`), `GET /customers/{id}/credit` with cursor pagination, the printable
  payment receipt, and `GET /customers` with `with_balance`. Sales paid with a `STORE_CREDIT` method charge the customer in the same transaction under a
  row lock of the customer (two simultaneous sales cannot exceed the limit), a void writes the `REVERSAL`, and the sale receipt shows `credit_balance`
  ("Saldo pendiente"). New cash ledger entry type `CUSTOMER_CREDIT_PAYMENT`: cash payments add to the expected cash and appear as
  `customer_credit_payments` in the session summary and the Z report. Events `customer.credit_charged`, `customer.credit_payment_recorded` and
  `customer.credit_adjusted`; error codes `CREDIT_NOT_ALLOWED`, `CREDIT_LIMIT_EXCEEDED`, `CUSTOMER_REQUIRED` and `CREDIT_OVERPAYMENT`. New permission
  `customers.credit.payment` (not sensitive; cashier, supervisor, admin). Migrations: Customers `CustomerCreditAccounts`, Cash `CustomerCreditPaymentEntry`
  (widens `cash_session_entries.type`), Sales `ReceiptCreditBalanceLine` (adds the "Saldo pendiente" block after the "Cambio" block of the default 58 and
  80 mm receipt templates, edited or not, when that block is still there and the credit block is not). A `STORE_CREDIT` payment method is created by
  the administrator (`POST /payment-methods`); none is seeded.
- Layaway with partial payments, "separados" (PAG-03): `POST /sales/{id}/layaway` (DRAFT to PARTIALLY_PAID with a deposit of at least
  `layaway_min_deposit_percent` of the total, a customer other than Consumidor final, no `STORE_CREDIT`, optional `expires_at`),
  `POST /sales/{id}/payments` (installments in the open cash session of the caller's register, on any day or session; when they reach the balance the sale
  is completed in the same transaction: ticket number of that register, stock out, `sale.completed` with all the payments) and
  `POST /sales/{id}/cancel-layaway` (audited; refund in cash out of the open session, or as customer credit with a `STORE_CREDIT` method). The stock is
  reserved while the layaway lasts (`inventory.stock_reservations`, `stock_levels.reserved`, modifier consumptions included) and released on completion
  or cancellation. `GET /sales?status=PARTIALLY_PAID` lists layaways with `paid_total`, `balance`, `expires_at` and an `expired` flag (nothing is cancelled
  automatically); the receipt of a layaway shows total, paid, balance and expiry. `GET` and `PATCH /settings/sales` (`settings.payments.manage`):
  `layaway_min_deposit_percent` (default 20) and `layaway_days` (default 30). Events `sale.layaway_created`, `sale.layaway_payment_recorded` and
  `sale.layaway_cancelled`; error codes `DEPOSIT_TOO_LOW`, `METHOD_NOT_ALLOWED` and `SALE_NOT_PARTIALLY_PAID`. New sensitive permission
  `sales.layaway.cancel` (supervisor and admin). Migrations: Sales `LayawayPartialPayments` (sale columns, `CANCELLED` status, `sales_settings`, and the
  "SEPARADO" block after the "Saldo pendiente" block of the default receipt templates, edited or not, when that block is still there and the layaway block
  is not), Inventory `StockReservations`.
- Loyalty points and coupons (CLI-03). Points: a single program (`GET`/`PATCH /settings/loyalty`, `marketing.coupons.manage`, audited, off by default;
  `amount_per_point`, `point_value`, `min_points_to_redeem`), the append-only `customer_loyalty_entries` ledger (`EARN`, `REDEEM`, `REVERSAL`, `REFUND`,
  `ADJUSTMENT`), `GET /customers/{id}/loyalty` with cursor pagination and `POST /customers/{id}/loyalty/adjustments` (`customers.credit.manage`, reason
  required, audited). A sale redeems points with `PUT`/`DELETE /sales/{id}/loyalty`; the points are redeemed and the earned ones (floor of the net total
  paid with money over `amount_per_point`) credited at completion under the customer row lock, also when the last layaway payment completes the sale, and
  a void reverses both. Coupons live in Sales (`GET`/`POST /coupons`, `GET`/`PATCH`/`DELETE /coupons/{id}`, `marketing.coupons.manage`): PERCENT or AMOUNT,
  validity dates, minimum purchase, `max_uses`, `max_uses_per_customer`, applied with `PUT`/`DELETE /sales/{id}/coupon`, consumed at completion under a
  lock of the coupon (two sales cannot take the last use) and released on void. Receipts show "Puntos ganados" and "Saldo de puntos". Events
  `loyalty.points_earned`, `loyalty.points_redeemed`, `coupon.created`, `coupon.updated` and `coupon.redeemed`; error codes `INSUFFICIENT_POINTS`,
  `COUPON_INVALID` (with a `reason`), `DOCUMENT_DISCOUNT_TAKEN` and `LOYALTY_DISABLED`. Migrations: Customers `LoyaltyPoints`, Sales `LoyaltyAndCoupons`
  (adds the loyalty block after the layaway block of the default receipt templates, edited or not, when that block is still there and the loyalty block is
  not).
  A layaway cannot start with a points or coupon discount (`LAYAWAY_DISCOUNT_NOT_ALLOWED`, 409): they are only redeemed at completion, where they could
  have expired or been spent; remove them before starting the layaway. Both ledgers are ordered by a `seq` identity (Customers `LedgerSequence`), a
  customer with a credit balance cannot be anonymized (`CREDIT_BALANCE_OUTSTANDING`, 409), and the loyalty balance stays within +/- 1,000,000,000; a void
  with the balance at that bound writes a `REVERSAL` or `REFUND` of 0 points (Customers `LoyaltyZeroReversal`), so the ledger reconciles row by row.

### Changed

- The document discount of a sale has a `source` (`MANUAL`, `LOYALTY` or `COUPON`, with `loyalty_points`, `coupon_id` and `coupon_code`); a sale holds only
  one, and a second one returns `DOCUMENT_DISCOUNT_TAKEN` (409). Loyalty and coupon discounts are not limited by the cashier discount limit.
- New sale status `CANCELLED` (PARTIALLY_PAID to CANCELLED) and the transitions DRAFT to PARTIALLY_PAID and PARTIALLY_PAID to COMPLETED. `SaleDto` adds
  `layaway_expires_at`, `layaway_balance`, `cancelled_at`, `cancel_reason` and `cancelled_by`; `SaleSummaryDto` adds `paid_total`, `balance`, `expires_at`
  and `expired`; the receipt document `ticket_number` can be null (a layaway has none yet) and adds `layaway`. `ICashLedger.RecordSalePaymentsAsync` takes
  a `firstSequence` so the installments of one sale have their own ledger entries.
- `GET /customers/{id}` and the customer export add `credit_enabled` and `credit_limit`; the cash session `summary` adds `customer_credit_payments`; the
  receipt document adds `credit_balance`. A voided `STORE_CREDIT` payment no longer asks for a manual refund in `payment.refunded`.

### Upgrade notes

- Rolling back Sales `LayawayPartialPayments` or Inventory `StockReservations` is refused while layaways exist (the down migrations fail fast): complete or
  cancel the layaways in progress first; cancelled sales must be removed, or the database kept on the new version.

## [0.3.0] - 2026-12-04

Phase 2, advanced catalog and reports: product variants with option attributes, modifiers as sale sub-lines with stock consumption, the margin
report and the inventory valuation.

Breaking changes: none in the HTTP API (every response change is an added field). Migrations (forward-only, applied by `pos migrate`; all additive):
Catalog `ProductOptionsAndVariantAttributes` and `ModifierGroups`, Sales `SaleLineModifiers` (it also updates the default 58 and 80 mm receipt
templates when they were never edited). Workers and API must be upgraded together (see Upgrade notes).

### Upgrade notes

- Export workers must be upgraded together with the API: the margin and inventory-valuation definitions only exist in the new version, so an older worker
  marks those jobs `FAILED`. Stop the older workers before deploying; after a rollback, margin and inventory-valuation exports that ended `FAILED` must be
  requested again.
- An older API does not recheck access to margin and inventory-valuation exports. Before rolling back (or while an older API serves the same database),
  retire those exports so the older version cannot deliver them:
  `UPDATE reporting.export_jobs SET expires_at = now() WHERE report IN ('margin', 'inventory-valuation') AND status = 'COMPLETED';` (the expiry job then
  deletes the files) and `UPDATE reporting.export_jobs SET status = 'FAILED', error = 'retired before rollback' WHERE report IN ('margin', 'inventory-valuation') AND status IN ('PENDING', 'PROCESSING');`.
  A worker of this version only completes a job that is still `PROCESSING`, so a job retired while it was being built stays `FAILED` and its file is
  deleted; the retirement can therefore run with the current workers still up.

### Added

- Product options and variants with attributes (CAT-02): `PUT /products/{id}/options` defines up to 3 option axes (Talla, Color...) with up to 50
  values each (axes fixed once defined: `OPTIONS_LOCKED`; a value used by a variant stays: `OPTION_VALUE_IN_USE`), `POST /products/{id}/variants` and
  `POST /products/{id}/variants/generate` create one variant per combination (own SKU, barcodes, price, cost and threshold; at most 100 per product,
  `VARIANT_COMBINATION_TAKEN`, `PRODUCT_HAS_NO_OPTIONS`, `VARIANT_LIMIT_EXCEEDED`), `PATCH /variants/{id}` edits SKU, threshold, barcodes and
  re-combines, and `POST /variants/{id}/archive|restore|make-default` manage the lifecycle (`VARIANT_IS_DEFAULT`, `LAST_ACTIVE_VARIANT`). The product row
  lock serializes variant changes and its version moves with them. `GET /products/{id}` adds `options` and `variants` (`variant` stays the default
  variant), the POS search, lookup and catalog snapshot add `option_values` per variant and leave archived variants out, and the CSV export writes one row
  per variant with an `options` column (`Talla=M;Color=Rojo`); the import does not create options and rejects rows with a non-empty `options` column
  (`OPTIONS_NOT_SUPPORTED`). New events `variant.created`, `variant.updated`, `variant.archived` and `variant.restored`. Catalog migration
  `ProductOptionsAndVariantAttributes` (three new tables with the standard audit columns, no change to existing ones).
- Modifiers (CAT-05): modifier groups (`GET|POST /modifier-groups`, `GET|PATCH /modifier-groups/{id}` with `If-Match`,
  `POST /modifier-groups/{id}/archive|restore`) with 1 to 30 options each (`price_delta` >= 0, optional `consumes_variant_id` and
  `consumes_quantity`) and a `min_select`/`max_select` range, assigned to a product with `PUT /products/{id}/modifier-groups` (up to 10;
  `MODIFIER_GROUP_INACTIVE`, `MODIFIER_CONSUMPTION_INVALID` when a consumed variant does not track stock or has modifiers itself). `GET /products/{id}`
  adds `modifier_groups` and the POS lookup, search and catalog snapshot list the active groups with their active options. `POST /sales/{id}/lines`
  and `POST /pricing/preview` accept `modifiers: [option_id]` (`MODIFIERS_INVALID`, one field error per group). Each option becomes a sub-line
  (`parent_line_id`, `is_modifier`, `modifier_option_id`) with the quantity of the parent, `unit_price` = `price_delta` and the parent's tax profile
  and variant; the line discount of the parent does not reach it, the document discount prorates over it and `no_discount` applies; a direct change
  of a sub-line answers `LINE_IS_MODIFIER`, deleting the parent deletes them, split moves them with the parent and sub-lines do not count in the line
  limit. Checkout writes `MODIFIER_CONSUMPTION` stock movements in the same transaction and with the same negative-stock rules (`INSUFFICIENT_STOCK`
  lists the consumed variant), the sub-line takes the unit cost as `unit_cost_snapshot`, and a void reverses them (`SALE_VOID`, still idempotent). The
  receipt prints sub-lines under the parent with `+` (and the amount when `price_delta` > 0); `sale.completed` lines gain the optional `is_modifier`
  and `parent_line_no`. Reporting adds a sub-line's money and cost to the row of the variant of its parent without units or counts, and the facts
  rebuild gives the same rows. New events `modifier_group.created`, `modifier_group.updated` and `modifier_group.archived`. Migrations: Catalog
  `ModifierGroups` (three new tables) and Sales `SaleLineModifiers` (three columns and a self reference on `sale_lines`, and an update of the seeded
  default 58 and 80 mm receipt templates that is applied only to templates still at version 1 with the original lines block).
- Margin report (REP-04): `GET /reports/margin` with the dimensions of the sales report (default `category`, at most two) and the metrics `units`,
  `sales_count`, `net`, `cost`, `gross_margin` and `margin_pct` (two decimals, `null` when net is 0, computed from the totals for the totals row).
  It needs `reports.margin.read`, honors `basis=sale_date|accounting_date` (voids subtract their cost too), is audited on every request, JSON or
  export, and exports to CSV and PDF with `reports.export`. Lines without a cost snapshot (products that do not track stock) count cost 0.
- Inventory valuation (REP-05): `GET /reports/inventory-valuation` values the current stock (on hand x average cost, the catalog cost when there is
  no average; negative stock is valued 0 and counted in `negative_count`) by `variant`, `category` or `branch`, with the `branch_id`, `category_id`
  and `include_zero` filters. It needs `reports.inventory.read` with branch scope and exports to CSV and PDF with `reports.export`; the asynchronous
  export above 10,000 rows rebuilds the snapshot when the job runs. The new `IStockValuationQuery` contract of Inventory is internal-only (no HTTP
  endpoint). No migrations.

### Changed

- `IInventoryLedger.RecordSaleAsync` returns the unit costs and the consumption results (`SaleStockResult`) instead of the plain list, `ReceiptLine` has an
  `IsModifier` flag, and the statistics consumers of Catalog and Customers (and the customer purchase history) ignore modifier sub-lines so units are
  not counted twice. Sales that were discarded report the lines that are not modifiers.

## [0.2.0] - 2026-12-04

Phase 2, store operations: branch and register administration, physical counts, transfers between branches, parking and splitting of sales, and
the new Purchasing module (suppliers, purchase orders and goods receipts).

Breaking changes: opening a cash session on an inactive register now answers `409 REGISTER_INACTIVE` instead of
`422 VALIDATION_FAILED` (see Changed).

Migrations (forward-only, applied by `pos migrate`; all additive): Organization `CaseInsensitiveCodeIndexes` and `RetiredTicketPrefixes`,
Inventory `StockCountsAndTransfers`, Sales `ParkAndSplit` and the first migration of the new `purchasing` schema (`Initial`). The permission
catalog is seeded after every migration, so `purchasing.orders.manage` appears on an existing installation without extra steps.

### Added

- Branches and registers (CFG-04): `POST /branches`, `PATCH /branches/{id}`, `POST /branches/{id}/deactivate|activate|make-main`, `POST /registers`,
  `PATCH /registers/{id}`, `POST /registers/{id}/deactivate|activate`, `PATCH /terminals/{id}` (rename) and the `status` filter of
  `GET /branches` and `GET /registers`, all with `settings.branches.manage`, `If-Match` and audit. Deactivating a register revokes its terminals;
  `next_ticket_number` can only go up and a ticket prefix a register stopped using cannot be taken by another register.
- Physical counts (INV-04): `/stock-counts` (create FULL or PARTIAL, `PUT /{id}/lines` SET or ADD, `submit`, `reopen`, `post`, `cancel`, list and
  detail with blind count). Posting writes one `COUNT_ADJUST` movement per difference; above the adjustment approval threshold it needs
  `inventory.count.approve` or a supervisor override. Event `stock.count_posted`.
- Transfers between branches (INV-05): `/stock-transfers` (create, `PUT /{id}/lines`, `dispatch`, `receive`, `cancel`, list by branch,
  direction and status). Dispatch and receipt use `inventory.transfer.dispatch` and `inventory.transfer.receive`; a shortfall at reception sets
  `has_discrepancy`. Events `stock.transfer_dispatched`, `stock.transfer_received` and `stock.transfer_discrepancy`.
- Parked sales (POS-02): `POST /sales/{id}/park` and `POST /sales/{id}/resume`, at most 20 parked sales per register, `GET /sales?status=PARKED&register_id=`
  (also `register_id` as a filter of the other statuses). The 24-hour draft purge also discards stale parked sales. New sale fields `parked_at`,
  `parked_by`, `parked_label`, `split_from_id`, `split_into`.
- Split sale (POS-05): `POST /sales/{id}/split` into 2 to 10 child DRAFT sales with line and document discounts carried over (amounts prorated);
  the original becomes `SPLIT`. Event `sale.split`.
- Purchasing (COM-01, COM-02, COM-03): `/suppliers` (CRUD, `?q=`, `GET|PUT /{id}/products`), `/purchase-orders` (create, `PATCH`, `PUT /{id}/lines`,
  `approve`, `cancel`, `close`) and `/goods-receipts` (create against an order or direct, `PUT /{id}/lines`, `post`, `cancel`). Posting a receipt
  enters the stock as `PURCHASE_RECEIPT` movements (recalculating the average cost), updates the order and the supplier last cost in one transaction.
  Events `supplier.created`, `supplier.updated`, `purchase_order.approved`, `purchase_order.closed` and `purchase_receipt.posted`.
- New permission `purchasing.orders.manage` (create, edit, cancel and close purchase orders; not sensitive; granted to the administrator and
  supervisor roles). Reading orders and receipts uses `purchasing.suppliers.read`.
- Events `branch.created|updated|deactivated|activated` and `register.created|updated|deactivated|activated`.
- New error codes (each with Spanish and English titles): `BRANCH_CODE_TAKEN`, `REGISTER_CODE_TAKEN`, `TICKET_PREFIX_TAKEN`, `BRANCH_IS_MAIN`,
  `BRANCH_HAS_ACTIVE_REGISTERS`, `BRANCH_INACTIVE`, `REGISTER_INACTIVE`, `REGISTER_HAS_OPEN_SESSION`, `TICKET_NUMBER_DECREASE`,
  `COUNT_ALREADY_OPEN`, `COUNT_NOT_EDITABLE`, `COUNT_APPROVAL_REQUIRED`, `TRANSFER_SAME_BRANCH`, `TRANSFER_OVER_RECEIPT`, `TRANSFER_NOT_EDITABLE`,
  `PARKED_LIMIT_EXCEEDED`, `SALE_REGISTER_MISMATCH`, `SPLIT_INCOMPLETE`, `SUPPLIER_DUPLICATE`, `SUPPLIER_IN_USE`, `SUPPLIER_INACTIVE`,
  `PO_NOT_EDITABLE`, `PO_NOT_RECEIVABLE`, `OVER_RECEIPT_NOT_ALLOWED` and `RECEIPT_NOT_EDITABLE`.

### Changed

- Opening a cash session or creating a pairing code on an inactive register (or a register of an inactive branch) answers `409 REGISTER_INACTIVE`;
  before, opening a session answered `422 VALIDATION_FAILED` on `register_id`.
- Branch codes, register codes (within a branch) and ticket prefixes are unique ignoring case (the indexes are now on `lower(...)`).
- `If-Match` is optional on the transition actions of counts, transfers and purchase orders and receipts (`submit`, `reopen`, `post`, `dispatch`,
  `receive`, `approve`, `cancel`, `close`): it is checked when sent and every response carries the `ETag`.
- Branch and register deactivation and creation are serialized with row locks, so a branch never ends up inactive with an active register.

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

[Unreleased]: https://github.com/openpos-dev/openpos-backend/compare/v0.5.0...HEAD
[0.5.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/openpos-dev/openpos-backend/releases/tag/v0.1.0
