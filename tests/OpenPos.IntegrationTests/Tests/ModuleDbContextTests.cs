// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.IntegrationTests.Probe;
using OpenPos.Modules.Platform.Contracts;
using OpenPos.Modules.Platform.Domain;
using OpenPos.Modules.Platform.Infrastructure.Persistence;
using OpenPos.SharedKernel;

namespace OpenPos.IntegrationTests.Tests;

public sealed class ModuleDbContextTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private async Task EnsureProbeTableAsync()
    {
        await ExecuteSqlAsync("CREATE SCHEMA IF NOT EXISTS probe");
        await ExecuteSqlAsync(
            """
            CREATE TABLE IF NOT EXISTS probe.widgets (
                id uuid PRIMARY KEY, name text NOT NULL, version int NOT NULL,
                created_at timestamptz NOT NULL, updated_at timestamptz NOT NULL, created_by uuid NULL)
            """);
        await ExecuteSqlAsync("DELETE FROM probe.widgets");
    }

    [Fact]
    public async Task Entity_framework_and_dapper_share_one_connection_and_transaction_and_roll_back_together()
    {
        await WithScopeAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await using var tx = await uow.BeginAsync();

            var db = sp.GetRequiredService<PlatformDbContext>();
            db.SystemState.Add(new SystemStateEntry { Key = "via-ef", Value = "1", UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            await sp.GetRequiredService<ISystemStateStore>().SetAsync("via-dapper", "1");

            // Both see each other's uncommitted rows because they use the same transaction.
            (await sp.GetRequiredService<ISystemStateStore>().GetAsync("via-ef")).ShouldBe("1");
            (await db.SystemState.CountAsync()).ShouldBe(2);

            await tx.RollbackAsync();
        });

        (await ScalarAsync<long>("SELECT count(*) FROM platform.system_state")).ShouldBe(0);

        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var db = sp.GetRequiredService<PlatformDbContext>();
            db.SystemState.Add(new SystemStateEntry { Key = "via-ef", Value = "1", UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            await sp.GetRequiredService<ISystemStateStore>().SetAsync("via-dapper", "1");
            await tx.CommitAsync();
        });

        (await ScalarAsync<long>("SELECT count(*) FROM platform.system_state")).ShouldBe(2);
    }

    [Fact]
    public async Task Audit_columns_and_the_version_are_maintained_and_stale_writes_are_rejected()
    {
        await EnsureProbeTableAsync();
        var creator = Guid.CreateVersion7();
        var widgetId = Guid.Empty;

        await WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ProbeDbContext>();
            var widget = Widget.Create("first");
            widgetId = widget.Id;
            db.Widgets.Add(widget);
            await db.SaveChangesAsync();

            widget.Version.ShouldBe(1);
            widget.CreatedAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-1));
            widget.UpdatedAt.ShouldBe(widget.CreatedAt);
            creator.ShouldNotBe(Guid.Empty);
        });

        // Two contexts load version 1; the first one wins, the second gets a concurrency conflict.
        await using var scopeA = Services.CreateAsyncScope();
        await using var scopeB = Services.CreateAsyncScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ProbeDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<ProbeDbContext>();
        var a = await dbA.Widgets.SingleAsync(w => w.Id == widgetId);
        var b = await dbB.Widgets.SingleAsync(w => w.Id == widgetId);

        a.Rename("from A");
        await dbA.SaveChangesAsync();
        a.Version.ShouldBe(2);
        a.UpdatedAt.ShouldBeGreaterThanOrEqualTo(a.CreatedAt);

        b.Rename("from B");
        var conflict = await Should.ThrowAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
        Services.GetServices<IExceptionMapper>().Select(m => m.Map(conflict)).OfType<OpenPos.SharedKernel.Results.Error>().Single().Code.ShouldBe(ErrorCodes.VersionMismatch);

        // If-Match: the client states the version it saw.
        await using var scopeC = Services.CreateAsyncScope();
        var dbC = scopeC.ServiceProvider.GetRequiredService<ProbeDbContext>();
        var c = await dbC.Widgets.SingleAsync(w => w.Id == widgetId);
        c.Rename("from C");
        dbC.SetExpectedVersion(c, 1);
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => dbC.SaveChangesAsync());

        (await ScalarAsync<string>("SELECT name FROM probe.widgets")).ShouldBe("from A");
        (await ScalarAsync<int>("SELECT version FROM probe.widgets")).ShouldBe(2);
    }

    [Fact]
    public async Task Created_by_is_stamped_from_the_current_actor()
    {
        await EnsureProbeTableAsync();
        var userId = Guid.CreateVersion7();

        await WithScopeAsync(async sp =>
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString())], "test"));
            sp.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = principal };

            var db = sp.GetRequiredService<ProbeDbContext>();
            db.Widgets.Add(Widget.Create("owned"));
            await db.SaveChangesAsync();
        });

        (await ScalarAsync<Guid>("SELECT created_by FROM probe.widgets")).ShouldBe(userId);

        // Outside HTTP there is no user, so the column stays empty.
        await WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ProbeDbContext>();
            db.Widgets.Add(Widget.Create("system"));
            await db.SaveChangesAsync();
        });
        (await ScalarAsync<long>("SELECT count(*) FROM probe.widgets WHERE created_by IS NULL")).ShouldBe(1);
    }
}
