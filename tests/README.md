# Tests

| Project | Needs a container? | Content |
| --- | --- | --- |
| `OpenPos.SharedKernel.Tests` | no | Value objects, rounding (HALF_UP / HALF_EVEN, increments), barcode check digits, Luhn, PAN detection and redaction, phone normalization, error catalog |
| `OpenPos.Modules.Identity.Tests` | no | PIN rules, password policy, lockout arithmetic, user / role / API key / session domain behaviour, the Annex A role mapping |
| `OpenPos.Modules.Organization.Tests` | no | NIT check digit and tax-id validator selection, business settings rules (currency lock, patch semantics), ticket numbering, terminal and register behaviour |
| `OpenPos.Modules.Catalog.Tests` | no | Scale barcode parser, SKU/prefix generation, tax period overlap and resolution order, category tree depth, product/variant/import-job rules, the CSV import planner |
| `OpenPos.Modules.Purchasing.Tests` | no | Suppliers (tax id normalization, patch semantics), the preferred-supplier rule, purchase order state machine and subtotal rounding, goods receipt rules and the over-receipt calculation |
| `OpenPos.Modules.Inventory.Tests` | no | The stock ledger aggregate (weighted average cost, on_hand <= 0 reset, D-05 negative rule, threshold crossing and re-arm, sign rules, on_hand = sum of movements for random sequences), adjustment reasons and state machine, approval threshold, alerts and discrepancies |
| `OpenPos.Modules.Cash.Tests` | no | Expected-cash formula table, difference/tolerance policy, breakdown sums, cash session state machine, movements, payment methods and register settings |
| `OpenPos.Modules.Customers.Tests` | no | Phone/e-mail normalization, search text, customer aggregate (consent, system customer, anonymization) |
| `OpenPos.Modules.Sales.Tests` | no | The totals engine (POS-04): `Pricing/pricing-cases.json` golden file (295 cases: 45 hand-written from the spec, 250 generated and computed by an independent exact-fraction reference implementation), random property tests, cash rounding, the discount limit math, the sale aggregate (state machine, merge rule, quantity rules, discounts, reprice), the payment planner (change, cash rounding), template syntax errors, ticket layout and the ESC/POS snapshots (`Printing/Snapshots`) |
| `OpenPos.Modules.Reporting.Tests` | no | Business-day cuts in America/Bogota (midnight boundary, ISO week), the projection of a sale into fact rows (ticket counters, categories, discounts, cost, payments, void rows), report dimensions/metrics catalog, export option parsing (format, delimiter, page size), export job lifetime |
| `OpenPos.Modules.Platform.Tests` | no | Backup retention (7/4/12 cuts, time zones, on-demand 30 days), the chunked AES-256-GCM file format (tamper, truncation, wrong key, KDF header), the manifest and migration comparison, secret-column rules, audit archive signature, fixed-window rate limiter over the memory store and its fail-open behaviour |
| `OpenPos.ArchitectureTests` | no | Dependency rules of the implementation plan for **every** `OpenPos.Modules.*` assembly, card-data names, endpoint access metadata, host/installer registration, and that every decimal of every `[IntegrationEventType]` payload serializes as a string (`IntegrationEventPayloadTests`) |
| `OpenPos.IntegrationTests` | **yes** (PostgreSQL 17) | The real API host and database: dispatcher pipeline, idempotency, outbox/inbox, audit hash chain, health, Problem Details, authorization, and the F1 to F7 scenarios (backups and restore cycle, audit API and archives, export-all, OpenAPI coverage, rate limiting, CORS) (reporting: sales and payments reports with `basis`, branch scope, CSV/PDF export, export jobs above 10,000 rows, dashboard, facts rebuild; customers: history, stats and their verification; catalog `units_30d`; sales: cart, price override, discounts and limits, CFG-05 through real lines, pricing preview, draft purge; cash and customers; inventory: adjustments, initial stock, sale stock contract, concurrency, low-stock alerts; catalog, taxes, CSV import/export, POS search; setup wizard, business settings and logo, terminals and pairing, ticket numbering, login / refresh / PIN / lockouts, roles, overrides, API keys) |

`tests/OpenPos.Benchmarks` is not a test project (BenchmarkDotNet, needs a container): see the Benchmarks section of the main README.

Run everything (the repository uses the Microsoft Testing Platform runner, see `global.json`):

```bash
dotnet test --solution OpenPos.slnx
dotnet test --project tests/OpenPos.SharedKernel.Tests
```

## Integration tests with Docker

Docker must be running; Testcontainers pulls `docker.io/library/postgres:17-alpine`.

## Integration tests with podman

There is no Docker daemon, so point Testcontainers at the podman socket and disable Ryuk (the resource reaper):

```bash
systemctl --user enable --now podman.socket
export DOCKER_HOST=unix:///run/user/$(id -u)/podman/podman.sock
export TESTCONTAINERS_RYUK_DISABLED=true
dotnet test --solution OpenPos.slnx
```

The fixture respects both variables when they are defined. When `DOCKER_HOST` is not set and a rootless podman socket exists at
`/run/user/<uid>/podman/podman.sock`, the fixture configures them itself. Rootless podman sometimes fails to tear down the
container network at the end of the run (`rootless netns: kill network process`); the fixture logs and ignores that error.
Stray containers can be removed with `podman rm -f $(podman ps -aq --filter ancestor=postgres:17-alpine)`.

## Writing an integration test

Derive from `ApiTestBase` and take the shared fixture in the constructor (the collection is `"api"`):

```csharp
public sealed class MyTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Example()
    {
        var cashier = await CreateCashierClientAsync();               // setup + paired terminal + cajero signed in by PIN
        var response = await cashier.Client.GetAsync("/api/v1/...");   // bearer token and X-Device-Token already set

        var result = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new MyCommand()));
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")).ShouldBe(1);
    }
}
```

* One PostgreSQL container and one `WebApplicationFactory<Program>` are shared by the whole collection. Respawn wipes the data of the
  schemas `platform`, `organization`, `identity`, `catalog`, `inventory`, `cash`, `customers`, `sales`, `reporting` and `purchasing` before every test, except the reference data (`organization.currencies`,
  `organization.currency_denominations`, `identity.permissions`, `inventory.adjustment_reasons`, `cash.cash_movement_reasons`, `sales.discount_reasons`); the default payment methods and Consumidor final are re-seeded after each reset; the roles, their permissions and the security settings are
  seeded again after each reset. **When you add a module, add its schema to `SchemasToInclude` in `OpenPosFixture`** (and its seed
  tables to `TablesToIgnore` or re-seed them in `ResetAsync`).
* `WithScopeAsync` runs code in a DI scope like a request would; `IOutboxProcessor.ProcessPendingAsync()` dispatches the outbox
  synchronously.
* `ScalarAsync` / `ExecuteSqlAsync` run SQL as the database owner, e.g. to inspect or tamper with rows.
* **The API host under test runs as the restricted `openpos_app` login role**, exactly like the default compose file (SEG-01 RN-3):
  `OpenPosFixture` gives the role a password through `Database__AppRolePassword`, the host connects with it
  (`OpenPosFixture.AppConnectionString`) and keeps the owner only in `ConnectionStrings__Migrations` (migrations and restore). So the whole
  suite proves normal operation without UPDATE/DELETE on `audit_log` and the ledgers; `LeastPrivilegeRoleTests` checks the grants and
  that tampering is denied. A table that a test creates by hand (such as the probe schema) must be granted to `openpos_app`
  explicitly. Use `Fixture.AppConnectionString` to open a connection as the application role.
* The test assembly contains a **probe module** (`Probe/`) with endpoints, commands, handlers, integration events and a
  DbContext used to exercise the building blocks; copy its patterns for new tests. `POST /api/v1/_probe/sensitive` is guarded by the
  sensitive permission `sales.void` and is handy for override tests.

### Getting an authenticated caller

All helpers go through the real API (the wizard, the user endpoints, the login endpoints), so they exercise the production code and
leave the database in a realistic state. They are idempotent within a test where it makes sense. Every client is disposed with the test.

| Helper | What you get |
| --- | --- |
| `await CompleteSetupAsync()` | Runs `POST /api/v1/setup` (business "Tienda de Prueba SAS", NIT `800197268-4`, COP, `America/Bogota`, admin `admin`, branch, "Caja 1" prefix `A-`, default terminal) and opens the SetupGate. Returns `SetupInfo(AdminUsername, AdminPassword, AdminUserId, BranchId, RegisterId, TerminalId, DeviceToken)` |
| `await CreateAdminClientAsync()` | `HttpClient` signed in as that administrator (runs the setup if needed) |
| `await CreateUserAsync(roleCode, username?, withPin = true, password?)` | A user with a system or custom role on all branches; returns `TestUser(Id, Username, Password, Pin, RoleCode)` |
| `await CreateSupervisorClientAsync()` | `(HttpClient Client, TestUser User)` for a new `supervisor` signed in with the password; `User.Pin` is the PIN to authorize overrides |
| `await CreateCashierClientAsync()` | `CashierSession(Client, User, TerminalId, DeviceToken, BranchId, RegisterId)`: a new `cajero` signed in by PIN on a newly paired terminal; `Client` sends `Authorization` and `X-Device-Token` |
| `await LoginAsync(username, password, deviceToken?)` | `HttpClient` with the bearer token of that user |
| `await PairTerminalAsync(adminClient, registerId)` | `(TerminalId, DeviceToken)` through the pairing-code flow |
| `CreateAuthenticatedClient(params string[] permissions)` / `(userId, permissions)` | A client whose user holds exactly those permissions (a throw-away role inserted with SQL). Permissions are resolved from the database like for any user; the token carries no permission claims |
| `NewClient()` | A plain client of the test host, disposed with the test |
| `Json` | The API's JSON options (snake_case, UPPER_SNAKE enums) for building bodies |
| `TestPassword` | The password of every helper-created user (long and not compromised) |
| `Clock` | The `TestClock` that replaces `IClock`: `Clock.Advance(TimeSpan)` moves lockout windows, override and refresh-token lifetimes without sleeping; it is reset before each test. Access tokens are still validated against the real time, so do not use a token issued after advancing the clock by more than its lifetime |

Rate limiting of public endpoints is effectively disabled in the test host (`RateLimiting:PublicPerMinute`), the asset store writes
to a temporary folder (`Assets:Path`), and `SetSetupCompletedAsync()` still exists when you only need the SetupGate open without any data.

### Catalog tests

`CatalogTestBase` (Tests/) adds helpers on top of `ApiTestBase`: `CreateCategoryAsync`, `CreateProductAsync`, `CreateTaxRateAsync`, `CreateTaxProfileAsync`,
`UploadCsvAsync` and `PatchAsync`/`PutAsync` with `If-Match`. CSV import jobs are processed by the Worker in production; in tests call
`RunImportJobsAsync()` (it runs `IImportJobProcessor.ProcessPendingAsync()` synchronously) after uploading and after applying.

### Purchasing tests

`PurchasingTestBase` (Tests/, on top of `StockDocumentTestBase`) adds `CreateSupplierAsync`, `CreateOrderAsync`, `ApprovedOrderAsync`, `CreateReceiptAsync`, `PostReceiptAsync` (optional Idempotency-Key, which must be a UUID, and X-Override-Token) and `OverrideTokenAsync`. The tests cover suppliers, orders, receipts, the Gherkin receipt against an order, the over-receipt rule and two concurrent posts on one order line.

### Inventory tests

`InventoryTestBase` (Tests/) adds `CreateVariantAsync` (tracked or not, `allow_negative_stock`, threshold, cost), `AdjustAsync`, `ReceiveAsync` (a posted CORRECTION entry with cost), `ImportInitialStockAsync`
and SQL checks (`OnHandAsync`, `MovementSumAsync`, `OutboxCountAsync`...). Sales does not exist yet, so the stock side of a sale is driven through the public contract:
`SellAsync(branch, saleId, offline, (variantId, quantity)...)` calls `IInventoryLedger.RecordSaleAsync` in a DI scope and `WithLedgerAsync(l => l.ReverseSaleAsync(id))` the reversal.
The contract joins the active transaction (`IUnitOfWork.BeginAsync`) or opens and commits its own, which the atomicity tests rely on. Tokens issued by `CreateAuthenticatedClient` carry a random
branch id: always pass `branch_id` explicitly.

### Cash tests

`CashTestBase` drives the sales side through `ICashLedger`/`ICashSessionGateway` (`SellAsync`, `SellByCardAsync`, `EnsureCanSellAsync`) and scripts what Sales will report with `SalesStubs` (`Blocking`, `Summaries`; reset per test).

### Sales tests

`SalesTestBase` (Tests/) adds `OpenTillAsync(role = "cajero")` (a user of that role on a freshly paired terminal, signed in by PIN, with the cash session of the register open: `Till(Client, User, TerminalId, BranchId, RegisterId, SessionId)`),
`NewProductAsync` (price, category, tax profile, `no_discount`, `allow_zero_price`, WEIGHT, barcodes), `NewSaleAsync`, `AddAsync`, `TryAddLineAsync`, `TryPatchLineAsync`, `TryLineDiscountAsync`, `TryDocumentDiscountAsync`
and `SendVersionedAsync` (sends `If-Match` from the sale's `version`, optionally `X-Override-Token`). Overrides are requested with `RequestOverrideAsync(till.Client, supervisor.Username, supervisor.Pin, permission)`;
note the caller of `/auth/override` must be authenticated. The first tax profile created becomes the default profile, so products without a profile are taxed by it. The draft purge is exercised by moving `Clock` and running the
`sales.draft-purge` job (`IScheduledJob`). To regenerate the pricing golden file after changing the generator: `OPENPOS_REGENERATE_GOLDEN=1 dotnet test --project tests/OpenPos.Modules.Sales.Tests`.

### Checkout tests (F5b)

`CheckoutTestBase` (Tests/) adds `CashPayment`/`CardPayment`/`TransferPayment`, `TryCompleteAsync`/`CompleteAsync` (If-Match and Idempotency-Key), `TryVoidAsync`, `PlainProductAsync` (no stock tracking; catalog products track stock by default),
`TrackedProductAsync` (with stock) and `StockAsync`. Ticket numbers look like `A-00000001`. `FaultInjector` (singleton in the factory) makes the next `ICashLedger.RecordSalePaymentsAsync` throw, to prove the atomicity of complete.
The fixture re-seeds the default print templates after every reset; `sales.void_reasons` is reference data.

### Platform tests (F7)

`PlatformTestBase` (Tests/) adds `SeedBusinessAsync` (sales through the till, a customer, an asset), `RowCountsAsync` (rows per table as a backup counts them), `WipeEverythingAsync`
(a lost database), `TakeBackupAsync`, `TakeScheduledBackupAsync` and `RestoreFileAsync` (the path `pos restore` uses). The test host has a backup key (`OpenPosApiFactory.BackupEncryptionKey`),
a temporary backups folder and an audit signing key. `Fixture.Factory.WithWebHostBuilder(...)` gives a second host with other settings (rate limits, no key).
