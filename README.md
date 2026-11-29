# OpenPOS Backend

Open-source point-of-sale backend: sales, payments, cash sessions, inventory, catalog, customers and reports for small and
medium retail, self-hosted, one business per installation with several branches. Built with .NET 10 and PostgreSQL 17 as a
modular monolith (Clean Architecture per module), exposing a documented REST API (`/api/v1`, OpenAPI 3.1).

* Licensed under the **AGPL-3.0-or-later** (see [LICENSE](LICENSE)).
* No card data is ever stored or processed: see the PCI section of [SECURITY.md](SECURITY.md).
* Functional specification: [`docs/spec/tdd.md`](docs/spec/tdd.md). Architecture and plan:
  [`docs/architecture/implementation-plan.md`](docs/architecture/implementation-plan.md).

> **Status:** MVP in progress. Phase F0 (foundations: building blocks, the `platform` module, hosts, test harness) and phase F1
> (the `organization` and `identity` modules: setup wizard, business settings, branches/registers/terminals, users, roles,
> authentication, overrides, API keys) are in place. The remaining business modules arrive in the following phases.

## Quickstart with Docker Compose

```bash
git clone https://github.com/openpos-dev/openpos-backend.git && cd openpos-backend
cp .env.example .env
# edit .env: set POSTGRES_PASSWORD, OPENPOS_APP_PASSWORD and JWT_SIGNING_KEY (see the comments in the file)
docker compose up -d
```

This starts `db` (PostgreSQL 17), the one-shot `migrate` job, `api` and `worker`. `migrate` connects as the database owner under a
PostgreSQL advisory lock, applies the migrations and gives the restricted `openpos_app` role its password; `api` and `worker` start
after it finished and run as `openpos_app` (see "Least-privilege database role" below).

| What | Where |
| --- | --- |
| API | `http://localhost:8080/api/v1` |
| Interactive docs (Scalar) | `http://localhost:8080/docs` |
| OpenAPI 3.1 document | `http://localhost:8080/api/v1/openapi.json` |
| Liveness / readiness | `/health/live`, `/health/ready` (database reachable and migrations applied) |

Until the first-run wizard completes, every endpoint except `/api/v1/setup*`, `/api/v1/auth*`, `/health*`, `/docs*` and the
OpenAPI document answers `423 SETUP_REQUIRED`.

### First run

`POST /api/v1/setup` (public, only while the installation is not configured) creates the business settings, the administrator,
the main branch, the register "Caja 1" and a default terminal in one transaction, and returns the device token of that terminal
once. `GET /api/v1/setup/status` tells whether it was done; `GET /api/v1/setup/currencies` lists the ISO 4217 currencies.

```bash
curl -sX POST localhost:8080/api/v1/setup -H 'content-type: application/json' -d '{
  "business": { "legal_name": "Mi Tienda SAS", "tax_id": "800197268-4", "country_code": "CO", "base_currency": "COP", "timezone": "America/Bogota" },
  "admin": { "username": "admin", "full_name": "Administrador", "password": "a-long-passphrase-of-your-own" }
}'
curl -sX POST localhost:8080/api/v1/auth/login -H 'content-type: application/json' -d '{"username":"admin","password":"a-long-passphrase-of-your-own"}'
```

Passwords need 10 to 128 characters, must not be in the embedded list of compromised passwords and must not contain the username or
the business name. Terminals are paired with `POST /api/v1/registers/{id}/pairing-codes` followed by `POST /api/v1/terminals/pair`.

Data lives in the named volumes `db-data` (PostgreSQL), `assets` (logos, uploads) and `backups`.

### Configuration

Everything is configured with `appsettings.json` and environment variables (double underscore for nesting):

| Variable | Purpose |
| --- | --- |
| `ConnectionStrings__Default` | PostgreSQL connection string used by the application |
| `ConnectionStrings__Migrations` | Optional connection string of the database owner (DDL rights): used by `pos migrate` and by the restore of a backup, never for normal requests |
| `Database__AppRolePassword` | When set, the migrator gives the `openpos_app` role this password (it becomes a login role). The compose `migrate` job sets it from `OPENPOS_APP_PASSWORD` |
| `Jwt__SigningKey` | HS256 signing key, 32+ characters (required) |
| `Jwt__Issuer`, `Jwt__Audience`, `Jwt__AccessTokenMinutes` | Token settings (defaults `openpos`, `openpos`, 15) |
| `Assets__Path` | Folder of the asset store (business logo); the compose files mount the `assets` volume at `/data/assets` |
| `Cors__AllowedOrigins__0` ... | Allowed browser origins |
| `RateLimiting__PublicPerMinute`, `RateLimiting__ApiKeyPerMinute` | Per-IP limit of public endpoints (120) and per-API-key limit (600); responses carry `RateLimit-*` headers |
| `Backups__EncryptionKey` | AES-256 key of the backups, base64 of 32 bytes (`openssl rand -base64 32`). Never stored in the database; without it backups refuse to run |
| `Backups__Path` | Backup folder (compose: the `backups` volume at `/data/backups`) |
| `Audit__RetentionYears`, `Audit__ArchiveSigningKey` | Audit retention (5 years) and the HMAC key that signs archived months |
| `Database__MigrateOnStartup` | `true` by default; the compose file sets `false` for `api` and `worker` because the `migrate` job does it |
| `Serilog__MinimumLevel__Default` | Log level |

### Backups, restore and full export

Generate the key once and keep a copy outside the server: `openssl rand -base64 32` goes into `BACKUPS__ENCRYPTIONKEY` of `.env`.
The worker takes a daily backup (03:00 business time by default; `PUT /api/v1/settings/backups`), keeps 7 daily / 4 weekly / 12 monthly
and raises `backup_overdue` on the dashboard after 48 hours without one. Manual backups: `POST /api/v1/backups` or the CLI. The CLI
works without the API (it ships in the API image under `/app/cli`):

```bash
docker compose exec api dotnet /app/cli/pos.dll backup
docker compose exec api dotnet /app/cli/pos.dll restore --file /data/backups/openpos-....opbak --key "$BACKUPS__ENCRYPTIONKEY"
docker compose exec api dotnet /app/cli/pos.dll export-all --output /data/backups/export.zip --password "a long passphrase"
dotnet run --project src/Hosts/OpenPos.Cli -- backup      # from a source checkout: backup | restore --file --key [--yes] | export-all --output [--password] | migrate
```

`POST /api/v1/backups/{id}/restore` needs the administrator's password and the phrase `RESTAURAR`; during a restore the API answers
503 `MAINTENANCE_MODE` (health checks excepted). Restore connects with `ConnectionStrings__Migrations` when set (the hardened role cannot
truncate the audit log). `POST /api/v1/system/export-all` queues a ZIP of CSV files without secrets (optional AES-256-GCM password) that is
downloaded from `GET /api/v1/exports/{job_id}/download`. Formats and decisions: `docs/adr/0009-f7-decisions.md`.

### Least-privilege database role

The initial migration creates a restricted role, `openpos_app`. It can `INSERT` and `SELECT` on `platform.audit_log` (no `UPDATE`,
`DELETE` or `TRUNCATE`, SEG-01 RN-3) and has no `UPDATE`/`DELETE` on the append-only ledgers (`stock_movements`, `cash_movements`,
`cash_session_entries`, `payments`), so a compromised application cannot rewrite history. **The compose file runs the API and the
worker as this role by default**:

* `migrate` (one-shot, owner connection, `pos migrate`) applies the migrations and runs `ALTER ROLE openpos_app LOGIN PASSWORD ...`
  with `OPENPOS_APP_PASSWORD`, on every `docker compose up` (so rotating the password is editing `.env` and running `up -d` again).
* `api` and `worker` connect as `openpos_app` and do not migrate at startup.
* The `api` container also receives the owner connection as `ConnectionStrings__Migrations`, used only by the restore of a backup
  (it truncates and reloads tables). Remove that variable if you prefer to restore with the CLI from a one-off container.

Outside compose, create the login yourself: run `pos migrate` with `Database__AppRolePassword` set and the owner as
`ConnectionStrings__Default`, then run the application with `Username=openpos_app` (and `ConnectionStrings__Migrations` pointing at the owner).

## Development

```bash
dotnet tool restore
dotnet build OpenPos.slnx -warnaserror
dotnet test --solution OpenPos.slnx          # integration tests need Docker or podman, see tests/README.md
scripts/check-spdx.sh                        # every .cs file must start with the SPDX header
```

Run the API locally (needs a PostgreSQL 17; `appsettings.Development.json` points to `localhost:5432`):

```bash
dotnet run --project src/Hosts/OpenPos.Api
dotnet run --project src/Hosts/OpenPos.Worker
dotnet run --project src/Hosts/OpenPos.Cli -- migrate     # CLI binary name: pos
```

### Repository layout

```
src/BuildingBlocks/   SharedKernel, Application.Abstractions, Infrastructure, Web (shared by every module)
src/Modules/<Module>/ Domain, Application, Contracts, Infrastructure (Platform, Organization, Identity; more per phase)
src/Hosts/            OpenPos.Api, OpenPos.Worker, OpenPos.Cli
tests/                SharedKernel.Tests, IntegrationTests (Testcontainers), ArchitectureTests
deploy/docker/        Dockerfiles of the API and the worker
docker-compose.yml   db + migrate + api + worker (the repository root has the compose file and .env.example)
docs/                 spec, architecture, adr, rfcs
```

The architecture rules (module boundaries, no card data in any type, every endpoint declares its permission) are enforced
by `tests/OpenPos.ArchitectureTests`. See [CONTRIBUTING.md](CONTRIBUTING.md) for how to add a module.

## Community

[Contributing](CONTRIBUTING.md) · [Code of Conduct](CODE_OF_CONDUCT.md) · [Security policy](SECURITY.md) ·
[Governance](GOVERNANCE.md)
