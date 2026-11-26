# Tests

| Project | Needs a container? | Content |
| --- | --- | --- |
| `OpenPos.SharedKernel.Tests` | no | Value objects, rounding (HALF_UP / HALF_EVEN, increments), barcode check digits, Luhn, PAN detection and redaction, phone normalization, error catalog |
| `OpenPos.ArchitectureTests` | no | Dependency rules of the implementation plan for **every** `OpenPos.Modules.*` assembly, card-data names, endpoint access metadata, host/installer registration |
| `OpenPos.IntegrationTests` | **yes** (PostgreSQL 17) | The real API host and database: dispatcher pipeline, idempotency, outbox/inbox, audit hash chain, health, setup gate, Problem Details, authorization |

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
        await SetSetupCompletedAsync();                              // open the SetupGate
        using var client = CreateAuthenticatedClient("catalog.read"); // JWT with these permissions
        var response = await client.GetAsync("/api/v1/...");

        var result = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new MyCommand()));
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")).ShouldBe(1);
    }
}
```

* One PostgreSQL container and one `WebApplicationFactory<Program>` are shared by the whole collection; Respawn wipes the
  data (schema `platform`, except the migrations history) before every test.
* `Client` is an anonymous client, `CreateAuthenticatedClient(...)` issues real access tokens through `JwtTokenService`
  (permissions travel as `perm` claims until the Identity module resolves them from the database).
* `WithScopeAsync` runs code in a DI scope like a request would; `IOutboxProcessor.ProcessPendingAsync()` dispatches the outbox
  synchronously.
* `ScalarAsync` / `ExecuteSqlAsync` run SQL as the database owner, e.g. to inspect or tamper with rows.
* The test assembly contains a **probe module** (`Probe/`) with endpoints, commands, handlers, integration events and a
  DbContext used to exercise the building blocks; copy its patterns for new tests.
