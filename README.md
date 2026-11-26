# OpenPOS Backend

Open-source point-of-sale backend: sales, payments, cash sessions, inventory, catalog, customers and reports for small and
medium retail, self-hosted, one business per installation with several branches. Built with .NET 10 and PostgreSQL 17 as a
modular monolith (Clean Architecture per module), exposing a documented REST API (`/api/v1`, OpenAPI 3.1).

* Licensed under the **AGPL-3.0-or-later** (see [LICENSE](LICENSE)).
* No card data is ever stored or processed: see the PCI section of [SECURITY.md](SECURITY.md).
* Functional specification: [`docs/spec/tdd.md`](docs/spec/tdd.md). Architecture and plan:
  [`docs/architecture/implementation-plan.md`](docs/architecture/implementation-plan.md).

> **Status:** MVP in progress. Phase F0 (foundations) is in place: building blocks, the `platform` module (outbox, inbox,
> idempotency, tamper-evident audit log), API/worker/CLI hosts, health checks, OpenAPI, deployment files and the test
> harness. Business modules arrive in the following phases.

## Quickstart with Docker Compose

```bash
git clone https://github.com/openpos-dev/openpos-backend.git && cd openpos-backend
cp deploy/.env.example deploy/.env
# edit deploy/.env: set POSTGRES_PASSWORD and JWT_SIGNING_KEY (see the comments in the file)
docker compose -f deploy/docker-compose.yml up -d
```

This starts three containers: `db` (PostgreSQL 17), `api` and `worker`. The API applies the database migrations at startup
under a PostgreSQL advisory lock, so replicas never migrate concurrently.

| What | Where |
| --- | --- |
| API | `http://localhost:8080/api/v1` |
| Interactive docs (Scalar) | `http://localhost:8080/docs` |
| OpenAPI 3.1 document | `http://localhost:8080/api/v1/openapi.json` |
| Liveness / readiness | `/health/live`, `/health/ready` (database reachable and migrations applied) |

Until the first-run wizard completes, every endpoint except `/api/v1/setup*`, `/api/v1/auth*`, `/health*`, `/docs*` and the
OpenAPI document answers `423 SETUP_REQUIRED`.

Data lives in the named volumes `db-data` (PostgreSQL), `assets` (logos, uploads) and `backups`.

### Configuration

Everything is configured with `appsettings.json` and environment variables (double underscore for nesting):

| Variable | Purpose |
| --- | --- |
| `ConnectionStrings__Default` | PostgreSQL connection string used by the application |
| `ConnectionStrings__Migrations` | Optional connection string with DDL rights, used only to run migrations |
| `Jwt__SigningKey` | HS256 signing key, 32+ characters (required) |
| `Jwt__Issuer`, `Jwt__Audience`, `Jwt__AccessTokenMinutes` | Token settings (defaults `openpos`, `openpos`, 15) |
| `Cors__AllowedOrigins__0` ... | Allowed browser origins |
| `RateLimiting__PublicPerMinute` | Per-IP limit for public endpoints (default 120) |
| `Database__MigrateOnStartup` | `true` by default; set `false` to migrate only with `pos migrate` |
| `Serilog__MinimumLevel__Default` | Log level |

### Hardened database role

The initial migration creates a restricted role, `openpos_app`, that can only `INSERT` and `SELECT` on `platform.audit_log`
(no `UPDATE`, `DELETE` or `TRUNCATE`), so a compromised application cannot rewrite the audit trail. The compose file connects
as the database owner for simplicity; in production run the application with the restricted role:

```sql
-- as the database owner (the POSTGRES_USER role)
ALTER ROLE openpos_app LOGIN PASSWORD 'a-long-random-password';
```

Then set `ConnectionStrings__Default` to `Username=openpos_app;...` and `ConnectionStrings__Migrations` to the owner
connection string (migrations need DDL rights; the readiness check only needs `SELECT`, which the role has).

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
src/Modules/<Module>/ Domain, Application, Contracts, Infrastructure (Platform today; more per phase)
src/Hosts/            OpenPos.Api, OpenPos.Worker, OpenPos.Cli
tests/                SharedKernel.Tests, IntegrationTests (Testcontainers), ArchitectureTests
deploy/               Dockerfiles, docker-compose.yml, .env.example
docs/                 spec, architecture, adr, rfcs
```

The architecture rules (module boundaries, no card data in any type, every endpoint declares its permission) are enforced
by `tests/OpenPos.ArchitectureTests`. See [CONTRIBUTING.md](CONTRIBUTING.md) for how to add a module.

## Community

[Contributing](CONTRIBUTING.md) · [Code of Conduct](CODE_OF_CONDUCT.md) · [Security policy](SECURITY.md) ·
[Governance](GOVERNANCE.md)
