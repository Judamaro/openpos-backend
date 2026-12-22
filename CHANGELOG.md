# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.9.0] - 2026-12-22

Cash sessions that can change hands: a till left open by a cashier who went away can be released and taken by another cashier without closing it, and the
POS can read the register name and the layaway rules with the permissions of a cashier. One migration (`CashSessionHolder`) and one new permission
(`cash.session.release`). Read the upgrade notes before upgrading with sessions open.

### Added

- `register_name` (string, nullable) in the cash session (`CashSessionDto`): the current name of the register, in `GET /registers/{id}/current-session`,
  the opening of a session and every other response that returns the session. It comes from the Organization contracts and is `null` when the register cannot be
  resolved, never an error. Permissions are unchanged (cashiers still cannot read `/registers`), so the POS no longer depends on the last receipt for the name.
  Compatible with current clients; no migrations.
- Releasing a cash session without closing it: `POST /registers/{id}/current-session/release` frees the OPEN session of a register from its cashier, and
  `POST /cash-sessions/{id}/claim` lets a cashier of that register take it and sell in it, so a till left open by someone else is no longer stuck until it is
  closed. Releasing needs the new sensitive permission `cash.session.release`, granted to the administrator only (a cashier can ask an admin for an
  override); it answers `409 SESSION_NOT_OPEN` or `409 SESSION_ALREADY_RELEASED`, and claiming one that has a cashier `409 SESSION_NOT_RELEASED`.
  Sessions carry `holder_id` and `holder_name` (`null` while released); `opened_by` stays the opener for the Z report. Both actions are audited
  (`cash.session.released`, `cash.session.claimed`). Migration `CashSessionHolder` adds `cash.cash_sessions.holder_id`, filled with the opener.

### Changed

- `GET /settings/sales` can now be read with `sales.create` as well as `settings.payments.manage`, so a cashier sees `layaway_min_deposit_percent` and
  `layaway_days` before starting a layaway instead of learning the minimum from `DEPOSIT_TOO_LOW`. `PATCH /settings/sales` still requires
  `settings.payments.manage`; the response is unchanged. Nobody loses access and there are no migrations.
- Only the holder of a session sells in it (or anyone, when it is shared), not its opener; a released session refuses sales with `403 FORBIDDEN`
  (`CASH_SESSION_RELEASED`) until someone takes it.

### Upgrade notes

- `pos migrate` applies `CashSessionHolder` (every existing session is held by its opener) and grants `cash.session.release` to the administrator role.
  Other roles do not receive it.
- Stop the 0.8.0 API instances before migrating. An older instance on the migrated schema opens sessions without a holder, and this version shows them as
  released and refuses their sales until a cashier claims them. The same happens to sessions that come from a 0.8.0 or older bundle loaded with
  `pos import-full` or from an older backup restored on this version. Either let the cashier claim the session, or give the ones that nobody released back to
  their opener: `UPDATE cash.cash_sessions s SET holder_id = s.opened_by WHERE s.holder_id IS NULL AND NOT EXISTS (SELECT 1 FROM platform.audit_log a WHERE
  a.entity_type = 'cash_session' AND a.entity_id = s.id::text AND a.action = 'cash.session.released');`
- After a rollback to 0.8.0 the holder is ignored: only the opener (or anyone, when the session is shared) sells in a session, even if it was released or
  taken by someone else.

## [0.8.0] - 2026-12-17

Concurrency fix in the catalog: replacing the modifier groups of a product now takes part in the product's optimistic concurrency, so two editors
can no longer overwrite each other's assignments silently. Breaking for clients that call `PUT /products/{id}/modifier-groups` without `If-Match`.
No migrations.

### Changed

- `PUT /products/{id}/modifier-groups` now requires the product's `If-Match`: `428 PRECONDITION_REQUIRED` without it and `412 VERSION_MISMATCH` when it is stale,
  checked before any other validation, so two editors can no longer overwrite each other's assignments silently. This is incompatible for clients that did not
  send it; the response carries the new product version in the body and in the `ETag`.

## [0.7.0] - 2026-12-16

Offline follow-ups: the decisions ADR 0017 left pending after 0.6.0 (sections 12 to 15). A revoked terminal stops a push batch already in flight, the
personal data copied into `CUSTOMER_DUPLICATE` conflicts is redacted on anonymization and, once a conflict is resolved, after a retention period, a late sync no longer guesses the
cash method of a legacy closed session, and offline sales are visible through the cashier's own sessions instead of the operator the terminal declared.
Read the upgrade notes before switching from 0.6.x: the Workers and the anonymization requests must be drained in order.

### Changed

- Revoking a terminal (or deactivating its register) also stops a push batch that was already admitted: every operation checks the terminal under a row
  lock before it applies, so the operations still pending are neither applied nor recorded and the push answers `401`; those already applied stay. The
  revocation waits at most for the operation in flight, never for the batch (ADR 0017 section 12).
- The personal data that a `CUSTOMER_DUPLICATE` conflict copies from the terminal (`name`, `document_type`, `document_number`, `phone`, `email` of
  `client_version`) is redacted (set to null, `id` kept, `pii_redacted_at` set) when the customer is anonymized, open or resolved (also the conflicts of the
  customers merged into it, which are the same person), and by a daily job for
  resolved conflicts older than `conflict_pii_retention_days` (new in `GET`/`PATCH /settings/sync`, 90 by default, 7 to 3,650). A redacted conflict still
  resolves with `KEEP_SERVER`; a `MERGE` without `merge_target_id` answers `400` on that field. `KEEP_CLIENT` on an open, redacted conflict answers
  `RESOLUTION_NOT_ALLOWED` (nothing is saved) when the phone of the terminal was the withheld field or when the redaction did not record that the terminal
  sent none: redacting now adds the non-personal marker `had_phone` (true or false) to `client_version`, and a conflict redacted before this version has no
  marker, which counts as unknown (ADR 0017 section 13).
- `POST /customers/{id}/anonymize` on an `ARCHIVED` (merged) customer answers `409 INVALID_STATE` and says to anonymize the customer it was merged into; an
  anonymized customer stays idempotent. Anonymizing the survivor now anonymizes, through the Sync consumer of `CustomerAnonymized`, the archived customers merged
  into it (reached only through resolved `MERGE` conflicts, chains of any length with no depth limit, never through routing aliases), with the new contract method `ICustomerMerge.AnonymizeArchivedAsync` (audit
  `customers.customer.anonymized` with `source = merged_into_anonymized`).
- A `MERGE` declares that both customers are the same person: it moves the contact of the duplicate to the target and a later anonymization of the target
  erases the duplicate through it. Every `MERGE` therefore also needs `customers.update` (`403 FORBIDDEN` otherwise), with a `merge_target_id` chosen by the
  caller or the default target: that one only holds a phone or e-mail the terminal typed, which does not prove it is the same person. Merges recorded before this version are taken as
  they are.
- Resolving a conflict with `MERGE` leaves an alias of the duplicate's id that already points at another customer (an offline document match) as it is:
  the merge says nothing about that customer, and pushes with the id already went there. `ICustomerMerge.SetPhoneAsync` (used by `KEEP_CLIENT`) now locks the incoming phone
  and the contact the customer holds, reloads it under the locks and answers `VERSION_MISMATCH` (retry) if the contact changed; the merge and the release
  reload the target under the row locks too.
- A session closed before `closing_cash_method_id` existed is no longer guessed on a late sync. The Cash migration `BackfillClosingCashMethod` (forward-only,
  SQL only) fills the column of the CLOSED sessions that have exactly one CASH-kind row among their stored method totals. When a late sale or movement reaches a
  session that still has it NULL, the document is applied and the expected cash and difference are recomputed as before, but the per-method totals are left
  as closed and the audit entry `cash.session.late_sync_unreconciled` records the session, branch, document and the candidate cash method ids; the
  `cash.session.late_sync` audit carries the new `method_totals_rewritten` flag (ADR 0017 section 14).
- `GET /sales` no longer lets a terminal put a sale in another cashier's view. A caller without `sales.receipt.reprint` or `reports.sales.read` sees, among the
  completed and voided sales, the ones he rang up online (`cashier_id`) and the ones a terminal pushed into a cash session that he opened; the operator a pushed
  sale claims (`cashier_id`, only checked to exist) no longer counts. Parked and layaway sales and the callers with broad visibility are unchanged. New
  column `sales.sales.sync_applied` (set only by the sync push, exposed as `sync_applied` in the sale and in the search rows) and new contract
  `ICashSessionDirectory` in `Cash.Contracts` (the sessions opened by a user, up to the end of the search period: a sale synced late is still found in a period
  that starts after its session closed). The Sales migration `SyncAppliedSales` is forward-only and
  backfills the column (ADR 0017 section 15).
- Merging a `CUSTOMER_DUPLICATE` conflict now moves the document (type and number together), phone and e-mail of the duplicate to the customer that stays
  where it lacks them and no other customer holds the value, and clears them from the archived duplicate (the name and the rest stay, `search_text` is
  rebuilt from the name): an archived record that kept them was still matched by the duplicate lookup and the unique indexes, so a later offline push could
  create a new `CUSTOMER_DUPLICATE` conflict copying personal data after the survivor was anonymized. The merge takes the contact advisory locks of the
  duplicate before its rows and answers `VERSION_MISMATCH` (retry) if the contact changed in between. New contract method
  `ICustomerMerge.ReleaseArchivedContactAsync` and one-shot Sync job `sync.archived-contact-release` do the same for the customers merged before this version. The job also anonymizes the archived duplicates whose final survivor, or any customer on the chain to it (an archived intermediate that 0.6.x let anonymize), was anonymized before this version
  (nothing else would erase them: the anonymize endpoint refuses archived customers), even when they hold no contact, and redacts the `CUSTOMER_DUPLICATE`
  conflicts of the customers anonymized before this version, whose redaction never ran (it is triggered by the anonymization event, which 0.6.x does not consume,
  and the daily retention job only handles resolved conflicts), so their open conflicts do not keep the copied personal data forever. Chains of merges are
  followed until their end, with no hop limit (a cycle or a fork leaves the record untouched and the job unmarked).

### Upgrade notes

- After `pos migrate`, reconcile by hand the sessions that audit entries with action `cash.session.late_sync_unreconciled` point to (`entity_id` is the
  session; `after.candidate_cash_method_ids` lists the CASH methods among its stored totals): their `cash_session_method_totals` still show the closing figures
  and not the late documents, while `expected_cash` and `cash_difference` of the session are up to date. Such entries appear only for sessions closed before
  `ClosingCashMethod` whose cash row the backfill could not identify (two or more CASH totals, or none).
- The `SyncAppliedSales` migration marks the existing sales that only the sync push can have produced: `offline_origin` with a `catalog_snapshot_version`,
  a `provisional_ticket_number`, `late_sync` or a `clock_skew_ms`. A pushed sale that has none of them (a ticket from a block, no catalog version, synchronized
  on time and without clock correction) cannot be told apart inside the Sales schema, so until the Sync job `sync.sales-sync-applied-backfill` runs it keeps
  `sync_applied = false` and stays visible to the operator it claims. The job (every 10 minutes) reads `sync.sync_operations` (`sale.completed_offline`,
  APPLIED or CONFLICT, with a document) whose `sale_flagged` is false and marks those sales through the Sales contract `ISaleSyncMarker`, then sets
  `sale_flagged = true`. It does not depend on time: the push of this version records `sale_flagged = true` in the same transaction that writes the sale
  with `sync_applied = true`, and an operation inserted by an older API instance (during a rolling upgrade, or after a rollback on the migrated schema) keeps
  the default `false` whenever it commits, so the next run finds it. The first run covers all the history. To check,
  `SELECT count(*) FROM sync.sync_operations WHERE type = 'sale.completed_offline' AND status IN ('APPLIED', 'CONFLICT') AND document_id IS NOT NULL AND NOT sale_flagged`
  should be 0 once the job has run (a partial index serves it), and so should
  `SELECT count(*) FROM sales.sales s JOIN sync.sync_operations o ON o.document_id = s.id AND o.type = 'sale.completed_offline' AND o.status IN ('APPLIED', 'CONFLICT') WHERE NOT s.sync_applied`;
  the job logs the number marked only when it is above zero. The process that runs the scheduled jobs must be up. New migration `SalesSyncAppliedFlag` in
  Sync (forward-only): adds `sync_operations.sale_flagged` with its partial index and drops `sync_settings.sales_sync_applied_scanned_until`, which an
  earlier migration of this release (`SalesSyncAppliedScannedUntil`) had added.
- The Sync job `sync.archived-contact-release` (every 15 minutes until it completes once) walks the resolved `MERGE` conflicts of `CUSTOMER_DUPLICATE` (with
  `merge_target_id`; `entity_id` is the duplicate) and, for each archived duplicate that still holds a document, phone or e-mail, follows the resolved `MERGE`
  conflicts from the target to the customer that finally stayed (a target merged again later; chains of any length, recorded merges only, routing aliases are
  not followed; there is no hop limit, and a cycle or a fork leaves the record untouched and the job unmarked, with a warning in the log). Before marking
  its completion the job also redacts, in a transaction per customer, the conflicts of the customers anonymized before this version (it walks the customers
  referenced by the `CUSTOMER_DUPLICATE` conflicts not redacted yet, and the customers they were merged into through resolved `MERGE` conflicts, so an archived
  intermediate anonymized under 0.6.x is found even when only redacted rows name it, and redacts for the anonymized ones); an exception leaves the run unmarked. When that customer, or any
  customer on the way to it, was anonymized before this version the duplicate is anonymized instead of handing its contact past that erasure (audit `customers.customer.anonymized` with `source = merged_into_anonymized`); otherwise the
  values it lacks (and nobody else holds) are given to it and cleared from the duplicate (audit `customers.customer.archived_contact_released`), and a value
  another customer holds is dropped. When the walk ends
  without failures it sets `sync.sync_settings.archived_contact_released_at` (new column, migration `ArchivedContactRelease`) and later runs do nothing. It
  cannot be undone: take a backup first if the contact data of merged duplicates must be kept as it was. While any 0.6.x instance can still resolve conflicts,
  its merges leave the contact on the archived record, and the job may have passed their conflicts already. The job runs when the upgraded Worker starts, so
  before starting it stop the conflict resolution on every 0.6.x instance and wait for the resolutions in flight to finish; if a 0.6.x merge still committed
  after the job passed it, the check below is not 0, and rerunning the job (see next sentence) repairs it. After a
  rollback to 0.6.x and a later upgrade, rerun it with `UPDATE sync.sync_settings SET archived_contact_released_at = NULL WHERE id = 1;`. To check,
  `SELECT count(*) FROM customers.customers WHERE status = 'ARCHIVED' AND (document_number IS NOT NULL OR phone_e164 IS NOT NULL OR email IS NOT NULL)`
  should be 0 once the column is set.
- Do not let API instances of 0.6.x serve `POST /sync/conflicts/{id}/resolve` once the conflict redaction of this version has run (the consumer of the
  anonymization event or the daily retention job). A 0.6.x instance does not know `pii_redacted_at`: it reads the null phone of a redacted `client_version` as
  missing and can close a `KEEP_CLIENT` without assigning the phone. During a rolling upgrade, or after a rollback to 0.6.x on the migrated schema, route
  the conflict resolution only to upgraded instances, or suspend it until every instance runs this version. Routing `POST /customers/{id}/anonymize`
  to upgraded API instances is not enough: the redaction and the cascade run in the Worker from the outbox, and a 0.6.x Worker dispatches `CustomerAnonymized`
  without them (the event is then consumed and lost for the cleanup). Switch between 0.6.x and this version, in either direction, in this order: (a) stop new
  `POST /customers/{id}/anonymize` requests. On a rollback, fence the job `sync.archived-contact-release` too, which also publishes `customer.anonymized` when it anonymizes an archived duplicate: set `sync.sync_settings.archived_contact_released_at` with `INSERT INTO sync.sync_settings AS s (id, ticket_block_size, conflict_pii_retention_days, created_at, updated_at, version, archived_contact_released_at) VALUES (1, 200, 90, now(), now(), 1, now()) ON CONFLICT (id) DO UPDATE SET archived_contact_released_at = COALESCE(s.archived_contact_released_at, now());` (it creates the settings row if it is missing and keeps the other values) and restart the upgraded Workers so no run is left in progress (after a later upgrade, rerun it as said above); (b) wait for the ones in flight to finish; (c) check that
  `SELECT count(*) FROM platform.outbox WHERE type = 'customer.anonymized' AND dispatched_at IS NULL` is 0 with only upgraded Workers running (upgrade: stop every
  0.6.x Worker first and let an upgraded Worker dispatch the pending events; rollback: let the upgraded Workers drain before any 0.6.x Worker starts).
  An event that used up `Outbox__MaxAttempts` is never picked again, so the count cannot reach 0 by waiting: with only upgraded Workers running, read its
  `last_error`, fix the cause, requeue it with `UPDATE platform.outbox SET attempts = 0, next_attempt_at = NULL WHERE type = 'customer.anonymized' AND dispatched_at IS NULL`
  (the redaction and the cascade are idempotent) and check the count again; do not switch while it is not 0; (d) only then switch the Workers and resume the requests. No 0.6.x Worker may run after an anonymization of this version commits.
  After a rollback, 0.6.x accepts `POST /customers/{id}/anonymize` on an archived (merged) customer again, but that does not complete the erasure: the document, phone or e-mail that a merge or the release job moved are on the survivor, still active; and a 0.6.x Worker does not redact the copies in `CUSTOMER_DUPLICATE` conflicts, so that personal data stays until a later upgrade and the rerun of `sync.archived-contact-release` described above (the daily retention job does not touch open conflicts). Under 0.6.x serve only the erasure of a merged customer that is the same person as its final survivor: find that survivor in `platform.audit_log` (the `customers.customer.merged` and `customers.customer.archived_contact_released` entries of the archived id (`entity_id`) hold `merged_into`; follow it hop by hop while the customer it names is ARCHIVED) and anonymize it, never an archived customer of the chain: anonymizing an archived intermediate under 0.6.x does not redact the open `CUSTOMER_DUPLICATE` copies that reference the other archived customers of the chain (under 0.6.x they stay), and the rerun of the job after a later upgrade does not anonymize the active survivor: it redacts those copies and anonymizes the archived customers merged into the anonymized intermediate, but contact already on the active survivor stays there. Defer every other erasure of a merged customer (a wrong merge, or contact that a 0.6.x merge left on an archived intermediate, which 0.6.x cannot edit) until this version runs again and `sync.archived-contact-release` has rerun. Then, for a wrong merge, trace each field from the archived customer: it leaves an archived customer only through an entry of it that lists the field in `moved_fields`, a `customers.customer.merged` or a `customers.customer.archived_contact_released` one (a `merged` entry written by 0.6.x has no `moved_fields` and moved nothing; the contact stayed until the release entry moved it), and goes to that entry's `merged_into`; keep following from there while that customer is ARCHIVED (it may have been merged again after the release), until the current survivor. The field reached it only if every hop lists it. The audit keeps field names, not values: read the survivor (`GET /customers/{survivor}`), check that no `customers.customer.updated` lists the field in `changed_fields` on any customer of the path after the field reached it (each intermediate and the survivor) and confirm the value of that read is the one of the archived customer (with the person or another record); if anything changed or cannot be confirmed, leave it. Clear it with `PATCH /customers/{survivor}` (the field sent as `null`, and `document_type` together with `document_number`, which are cleared as a pair) and the `ETag` of that same read in `If-Match`, never a fresher one; on `412` repeat the audit and value checks on a new read. That `PATCH` is not an anonymization: the `CUSTOMER_DUPLICATE` copies of the wrongly merged customer are not redacted by it, and the open ones keep them until they are resolved and the retention period passes.

## [0.6.0] - 2026-12-14

Phase 2, offline mode and synchronization: terminals keep selling without a connection and the server takes their queue back without duplicates. This is
the server side only; the client application is not part of this repository.

Breaking changes in the HTTP API: none for the existing endpoints (every change is a new endpoint, an optional parameter, an added field or a new error
code). Notes for integrators: the reports and the dashboard now accept `branch_id` repeated or `all` (a single `branch_id` keeps working), report responses
carry a new `incomplete` array, the dashboard carries `sync_conflicts_overdue`, the customer `status` can now be `ARCHIVED`, and the parameters saved
with a queued export job keep the branch filter as a list (`BranchFilter`), and the audit entry of a margin report records `branch_ids_requested` (an array) instead of `branch_id`. In C#, `ReportRequest`, `InventoryValuationRequest` and `DashboardQuery`
take `BranchIds` (a list of raw values) instead of `BranchId`. Migrations (forward-only, applied by `pos migrate`): Sync `Initial` and `Operations` (new `sync` schema),
Organization `TicketBlocksAndHeartbeat` and `TicketBlockUsedNumbers`, Sales `CatalogSnapshotVersion` and `OfflineSales`, Cash `LateSync` and `ClosingCashMethod`, Reporting `FactProjections`. The new `Sync` module is
registered in the API, the worker and the CLI.

### Added

- Offline bundle and numbering (OFF-01): `GET /health` (anonymous, no database, not rate limited, reachable in maintenance mode); the heartbeat takes
  `client_time`, `pending_operations` and `oldest_pending_at` and answers `clock_skew_ms`; `POST /terminals/current/ticket-blocks` reserves a block of
  consecutive ticket numbers of the register (`ticket_block_size`, 200 by default, 10 to 10,000, in `GET`/`PATCH /settings/sync`; at most two unused
  blocks per terminal, `TICKET_BLOCK_LIMIT`); `GET /terminals/current/offline-bundle` returns the bundle (users with PIN hash and permissions, payment methods with
  `offline_allowed`, business settings, catalog cursor; valid 24 hours) signed with ECDSA P-256 / SHA-256 over the exact bytes of the `bundle` string, and
  `GET /sync/bundle-key` publishes the public key for the terminal to pin (`SYNC_SIGNING_KEY_NOT_CONFIGURED`, 503). The catalog snapshot returns `catalog_version`.
  Audit actions `sync.ticket_block.issued` and `sync.offline_bundle.issued`.
- Idempotent push and pull (OFF-02): `POST /sync/push` (authenticated by the device token) applies 1 to 100 operations under a per-terminal advisory lock in
  `op_id` order, each in its own transaction, with a result per operation (`APPLIED`, `DUPLICATE`, `CONFLICT`, `REJECTED`) stored by `op_id`. Types:
  `sale.completed_offline` (the document of the terminal is stored as charged, validated for coherence and recalculated to detect a mismatch; stock with `offline_origin`,
  modifiers, loyalty points, `sale.completed` with `offline_origin: true`), `customer.created_offline` (merged by document through id aliases) and `cash.movement_offline`.
  `issued_at` follows the client time, corrected when the measured skew is above 5 minutes; block or provisional ticket numbers (the server assigns the next real number);
  sales and movements in a closed cash session are applied with `late_sync` and recompute the expected cash and the difference (audit `cash.session.late_sync`, event
  `cash.session_late_synced`); operations older than 72 hours raise `sync.stale_operations_received`. `GET /sync/pull?since=` returns the catalog changes, the changed
  customers, `bundle_changed` and an opaque cursor. Events `sync.batch_processed` and `sync.stale_operations_received`; error codes `TERMINAL_MISMATCH` and, in the results,
  `UNKNOWN_OPERATION`, `SALE_INVALID`, `TICKET_NUMBER_INVALID`, `CASH_SESSION_INVALID`, `CUSTOMER_INVALID` and `OPERATION_FAILED` (an unexpected failure, answered but not stored so the same `op_id` can be sent again). New contracts `ISaleSyncApplier`,
  `ICustomerSyncApplier`, `ICashSyncApplier` and `ITicketBlockService`.
- Conflicts inbox (OFF-03): conflicts never block the queue (`TOTALS_MISMATCH`, `CUSTOMER_MISSING`, `COUPON_OVERUSE`, `CUSTOMER_DUPLICATE`), listed by `GET /sync/conflicts`
  (`status`, `kind`, `terminal_id`, `overdue` after 48 hours) and read by `GET /sync/conflicts/{id}`; `POST /sync/conflicts/{id}/resolve` (`If-Match`, a note, audited as
  `sync.conflict.resolved`) with `KEEP_CLIENT`, `KEEP_SERVER`, `MERGE` or `DISCARD` as each kind allows. `MERGE` moves the sales of the duplicate customer to the target
  (`ICustomerMerge`, `ISaleCustomerReassignment`), leaves an alias and archives the duplicate. All of it under the `sync.conflicts.resolve` permission that Annex A already
  had. Events `sync.conflict_detected` and `sync.conflict_resolved`; error codes `RESOLUTION_NOT_ALLOWED`, `CONFLICT_ALREADY_RESOLVED`, `MERGE_NOT_ALLOWED` and `PHONE_TAKEN`.
- Multi-branch reports (OFF-04): sales, payments, margin, inventory valuation and the dashboard take `branch_id` repeated or `all` (a branch outside the caller's scope is 403);
  the facts of an offline sale use the day of `issued_at` (also when the facts are rebuilt), so a late sale lands on its day; `GET /branches/sync-status` (`reports.sales.read`)
  shows `last_sync_at`, `pending_operations` and `oldest_pending_at` per branch and terminal; reports and exports whose period includes the oldest pending operation of an
  active terminal carry `incomplete` (CSV and PDF exports print it as a note); the dashboard has `sync_conflicts_overdue`.
- Configuration: `Sync__BundleSigningKey` (ECDSA P-256 private key in PEM; `\n` may stand for newlines), passed to the API container by `docker-compose.yml` as
  `SYNC__BUNDLESIGNINGKEY` (documented in `.env.example`). The API logs a warning at startup when it is missing or invalid. Error titles in Spanish and English for every
  new code, now checked by `ErrorTitlesTests`.
- Documentation and verification (O5): the README section "Offline and sync" (bundle format and signature, `pin_hash`, ticket blocks, push and pull contracts, rules for the client,
  conflicts, multi-branch reports and `incomplete`); `samples/pricing-golden/pricing-cases.json`, the 295 POS-04 golden cases for client totals engines, kept identical to the
  test file by a test; property tests of the idempotency of the push (shuffled, duplicated and repeated lots leave the same state), clock skew boundary tests, the missing rows of
  the conflict policy, a load test (10 terminals pushing 500 sales each, about 20 seconds, nothing lost or duplicated) and OpenAPI tests for the new endpoints and the five
  reports; the OpenAPI summaries of payments, margin, inventory valuation and dashboard now describe `branch_id` and `incomplete`.

### Changed

- `CustomerStatus` has a new value, `ARCHIVED`, for a duplicate customer merged into another one (it keeps its id and its history and can no longer be changed or merged).
- `branch_id` of the reports and the dashboard is a repeatable query parameter (see above); the export job parameters keep the branch filter as a list and the margin audit entry records `branch_ids_requested`.
- The heartbeat answers `clock_skew_ms` and terminal listings show `clock_skew_ms`, `pending_operations` and `oldest_pending_at`.

- Review of the offline block (stricter and safer, none of it breaks the endpoints):
  - Offline sales: the payments must add up to exactly `total + rounding_adjustment` (over- and underpayments are `SALE_INVALID`), `rounding_adjustment` must be zero without a cash
    payment and be smaller than the total otherwise (a cash sale charged under other settings, for example a cash rounding increment that changed after the bundle was issued, is applied
    as charged and opens a `TOTALS_MISMATCH` whose `server_version` carries the expected `rounding_adjustment`, merged with the totals when they differ too); card numbers anywhere in an offline sale, customer or cash movement are `REJECTED SENSITIVE_DATA_REJECTED`
    (the push payload was not scanned before); the coupon is locked before the stock, as in the online sale; a coupon that is expired and also used up reports `COUPON_OVERUSE`.
  - Push: new error codes `OP_ID_CONFLICT` (an `op_id` already used by another terminal; not stored, nothing of the other terminal is returned) and `SYNC_BUSY` (`503` with `Retry-After`).
    A rejection that cannot be recorded, and a sale whose customer was created by a failed operation of the same batch, answer `OPERATION_FAILED` (retry) instead of a definitive result.
    The push is bounded per instance and the wait for the lock of a terminal is bounded: new settings `Sync__MaxConcurrentPushes` (16), `Sync__PushQueueTimeoutSeconds` (10) and
    `Sync__BatchLockTimeoutSeconds` (30). A terminal revoked while its batch waited is `401`; a failure publishing the events of the batch no longer hides the results.
  - Pull: a commit-safe watermark keeps the cursors from skipping rows whose transaction commits late. It is the earlier of the instant of the pull and the start of the oldest
    transaction in flight that holds a transaction id (`pg_stat_activity`, visible to the role of the application for its own sessions), minus `Sync__PullSafetyLagSeconds` (5),
    which is only the margin for the clock skew between the application (it stamps `updated_at`) and the database; it applies to the catalog and the customers. A long transaction
    holds changes back until it ends; a writer of another database role is invisible to it and only the margin covers it.
  - Push: operations are applied by the millisecond timestamp of their `op_id` (UUID v7) and, inside the same millisecond, in the order of the body (the random bits of the id do
    not order anything); results stay in body order.
  - Customers: aliases follow the customer that stays (a MERGE repoints the aliases that ended at the duplicate and the lookup follows chains, at most 8 hops); a customer created
    offline with the document of a merged customer resolves to the survivor; a merge is refused (`MERGE_NOT_ALLOWED`) when the duplicate has any store-credit or loyalty-ledger entry, not only a
    balance; a MERGE without `merge_target_id` is `400 VALIDATION_FAILED` on `merge_target_id` when the default match no longer holds the colliding phone or e-mail; a merge and an offline sale in flight for the duplicate lock the customer row, so no sale is left on the archived customer; an `ARCHIVED` customer cannot be given to
    a sale (`400 VALIDATION_FAILED`, `customer_id`) nor take store-credit charges, adjustments or loyalty earn and redeem (the void of a past sale still reverses).
  - The offline bundle leaves out the users that are locked at that moment. A cash session now records the cash method its closing totals were written with
    (`cash_sessions.closing_cash_method_id`), and a late sync rewrites that row even if another cash method is the default now (sessions closed before the column existed
    keep the previous way of choosing it).
  - Payment methods: changing the kind of a method is serialized with every write that makes history of it (ledger lines, closing totals, the closing cash method,
    declared counts): a kind change waits for those writes and then sees their history. A write that depends on a kind (a ledger line, the closing cash method, a declared
    count, which must be of a method that is not cash) and loses that race is refused: through the API it answers `409 INVALID_STATE` and can be retried, and an offline
    operation of the push gets `REJECTED` with `OPERATION_FAILED` (not stored, so the same `op_id` can be sent again). The per-method closing totals only take the lock and
    do not check the kind at save time. A refund line keeps the kind
    of the payment it gives back, and the late-sync rewrite of the closing totals checks that its method is still the cash one.
  - Locks: every sale takes the customer row (`FOR UPDATE`), then the coupon, then the stock, online (`complete`, last layaway payment) and offline alike; the offline path used to
    take a weaker customer lock that two concurrent sales of one customer upgraded into a deadlock.
  - Audit: the entries written while an offline operation is applied (`customers.customer.created`, `cash.movement.recorded`, `cash.session.late_sync`) carry the `terminal_id` of the
    pushing device and `source: "offline_sync"`, and `operator_claimed_by_terminal: true` when they name a user, because the push only authenticates the device (ADR 0017, decision 6).
  - Reporting: the facts of a day are written under a shared advisory lock of the day and the rebuild (nightly verification) holds it exclusively while it reads and replaces, so a late
    offline sale cannot be deleted by a rebuild that missed it. A new table `reporting.fact_projections` records the sales and voids already projected: a repair writes the records
    of what it rebuilt and the consumers skip a sale that has its record, so a repair followed by the event of a sale it already counted does not count it twice.

### Upgrade notes

- Facts of sales with `offline_origin` that were completed online before this version: the facts now count a sale with `offline_origin = true` on the day of `issued_at`. For a sale
  completed through `POST /sales/{id}/complete` that is the same day as before (the completion sets `issued_at`), but a **layaway** created with `offline_origin = true` keeps the
  `issued_at` of its creation, so its facts would move to that day. To refresh them, find the oldest such sale with
  `SELECT min(least(issued_at, completed_at)) FROM sales.sales, organization.business_settings AS business WHERE offline_origin AND completed_at IS NOT NULL AND (issued_at AT TIME ZONE business.timezone)::date <> (completed_at AT TIME ZONE business.timezone)::date;`
  (the two instants are compared as dates in the business time zone, `organization.business_settings.timezone`, the zone the facts use; the start of the range is the business date, in that same
  time zone, of the instant returned) and run the facts verification once over that range (there is no separate CLI command; the nightly job repairs the last `Reporting__VerificationDays` days): set
  `Reporting__VerificationDays` to the number of days since that date, restart the worker, let the 07:30 UTC run repair the facts, and set it back. Installations that never sent
  `offline_origin` through the API have nothing to do.
- Offline selling needs `Sync__BundleSigningKey`: `openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt` (see `.env.example` for the one-line form).
  Without it the API starts, logs a warning and answers `503 SYNC_SIGNING_KEY_NOT_CONFIGURED` to the bundle and the public key. Keep a copy outside the server: terminals pin the
  public key when they are paired, so changing the key means pairing them again.
- The bundle carries the Argon2id hashes of the PINs of the users that can sell or open a cash session (the accepted risk of ADR 0017); revoke a lost terminal at once and reset the
  PINs of its users.
- Ticket blocks leave gaps in the numbering of a register for the numbers a terminal does not use. A fiscal plugin that requires continuity must define its own sub-ranges.
- `sync_conflicts_overdue` and the conflicts inbox are global: conflicts have no branch, so a restricted user with `sync.conflicts.resolve` sees all of them.
- API and worker must be upgraded together.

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

[Unreleased]: https://github.com/openpos-dev/openpos-backend/compare/v0.9.0...HEAD
[0.9.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/openpos-dev/openpos-backend/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/openpos-dev/openpos-backend/releases/tag/v0.1.0
