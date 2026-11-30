# Contributing to OpenPOS

Thank you for helping. OpenPOS is licensed under the **AGPL-3.0-or-later**; by contributing you agree that your work is
distributed under that license. Please read the [Code of Conduct](CODE_OF_CONDUCT.md) first and report security problems
privately as described in [SECURITY.md](SECURITY.md).

The architecture (module layout, dependency rules, request and dispatcher pipelines, data model, API conventions and sequence
diagrams) is described in the [README](README.md#architecture). Read it before writing code: the layout, the dependency rules
and the naming are binding, and the architecture tests enforce them.

## Development setup

Requirements: the .NET SDK pinned in `global.json` (10.0.1xx), Docker or podman (integration tests start PostgreSQL 17 with
Testcontainers) and `git`.

```bash
git clone https://github.com/Judamaro/openpos-backend.git && cd openpos-backend
dotnet tool restore                      # installs dotnet-ef from .config/dotnet-tools.json
dotnet build OpenPos.slnx -warnaserror   # zero warnings is the bar
dotnet test --solution OpenPos.slnx      # runs unit, architecture and integration tests
```

Run the API against a local database:

```bash
docker run -d --name openpos-db -e POSTGRES_PASSWORD=openpos-dev-only -e POSTGRES_USER=openpos -e POSTGRES_DB=openpos \
  -p 5432:5432 postgres:17-alpine
dotnet run --project src/Hosts/OpenPos.Api       # migrates the database at startup; Scalar UI at http://localhost:8080/docs
```

Under podman see [tests/README.md](tests/README.md) for the two environment variables the integration tests need.

### Adding or changing a module

A module is four projects under `src/Modules/<Module>/` (`Domain`, `Application`, `Contracts`, `Infrastructure`) plus one
`IModuleInstaller`. Dependency rules are enforced by `tests/OpenPos.ArchitectureTests` for every module automatically:

1. Create the four projects named `OpenPos.Modules.<Module>.<Layer>` and add them to `OpenPos.slnx`.
2. Implement `IModuleInstaller` in the Infrastructure project (`AddServices`, `RegisterMigrators`, `MapEndpoints`). Use
   `services.AddModuleDbContext<T>(schema)`, `services.AddModuleMigrator<T>(...)` and `services.AddHandlersFromAssembly(...)`.
3. Add `new <Module>ModuleInstaller()` to the module list in `Program.cs` of `OpenPos.Api`, `OpenPos.Worker` and `OpenPos.Cli`.
4. Every endpoint declares `.RequirePermission("x.y.z")`, `.RequireAuthenticatedUser()` or `.AllowAnonymousPublic()`.
5. Generate migrations from the module's Infrastructure project:
   `dotnet ef migrations add <Name> -p <Infrastructure project> -s <Infrastructure project> -o Persistence/Migrations`.

## Workflow

* **Trunk-based development.** `main` is always releasable. Branch from `main`, keep branches short-lived, and open a pull
  request early. Small PRs are reviewed faster than large ones. Rebase on `main` before merging.
* Every PR needs green checks: `dotnet build -warnaserror`, `dotnet test`, `scripts/check-spdx.sh`, `scripts/check-style.sh`.
* Behaviour changes need tests (unit tests for domain logic, integration tests for endpoints and transactions).
* Changes to the architecture, the public API contract or a dependency need an **RFC**: open a GitHub issue labelled `rfc`
  describing the problem, the proposal, the alternatives and the impact, and wait for maintainer approval before implementing.
  Accepted decisions with lasting consequences are summarised in the pull request that implements them and, when they change
  the architecture, in the README.

## Commit messages: Conventional Commits

```
<type>(<scope>): <short summary in the imperative>

<body: what and why>

Signed-off-by: Your Name <you@example.com>
```

Types: `feat`, `fix`, `docs`, `refactor`, `perf`, `test`, `build`, `ci`, `chore`. Use `!` or a `BREAKING CHANGE:` footer for
incompatible changes. Typical scopes: `core`, `api`, `catalog`, `sales`, `inventory`, `cash`, `deploy`.

## Developer Certificate of Origin (DCO)

Every commit must carry a `Signed-off-by` line, certifying the [DCO 1.1](https://developercertificate.org/): you wrote the
change or have the right to submit it under the project license. Add it with `git commit -s`. Pull requests with unsigned
commits cannot be merged.

## Coding standards

* C# 14 / .NET 10, nullable reference types on, **warnings are errors**.
* One type per file, `sealed` by default, records for commands, queries and DTOs, file-scoped namespaces.
* Every `.cs` file starts with `// SPDX-License-Identifier: AGPL-3.0-or-later`. Run `scripts/add-spdx.sh` to add it and
  `scripts/check-spdx.sh` to verify.
* Names: `CreateProductCommand`, `CreateProductCommandHandler`, `CreateProductCommandValidator`, `ProductEndpoints`.
* Money is `decimal` (`numeric(19,4)`), never floating point; JSON money and quantities are strings.
* No business logic in endpoints: build the command, call `IDispatcher`, map the `Result` with `ToHttpResult()`.
* Never add a field, DTO property or column that could hold card data (`Pan`, `CardNumber`, `Cvv`, `Cvc`, `ExpiryDate`, `Track`).
  An architecture test fails the build if you do.

## Code style

Code style is checked automatically; the rules are:

* **GlobalUsings**: every project has one `GlobalUsings.cs` at its root with all its `global using` directives (`System.*`, then
  third parties, then `OpenPos.*`, alphabetical). No other `.cs` file may contain a `using` directive (EF-generated `Migrations/`
  excluded). `scripts/check-style.sh` and an architecture test enforce it.
* **XML docs**: every project under `src/` generates its documentation file and warnings are errors, so each public, protected or
  internal type and member needs `<summary>` (plus `<param>`, `<returns>`, `<inheritdoc />` where they apply).
* **Tests**: xUnit `Assert.*` (no assertion library), names like `Method_Condition_ExpectedResult`, `public sealed` classes.

## Reporting bugs and proposing features

Open an issue with the version, steps to reproduce, expected and actual behaviour (include the `X-Request-Id` of a failing
request when you have it). For features, reference the relevant user story of the specification or open an RFC.
