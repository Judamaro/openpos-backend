// SPDX-License-Identifier: AGPL-3.0-or-later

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
        await ExecuteSqlAsync("GRANT USAGE ON SCHEMA probe TO openpos_app");
        await ExecuteSqlAsync("GRANT SELECT, INSERT, UPDATE, DELETE ON probe.widgets TO openpos_app");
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
            Assert.Equal("1", (await sp.GetRequiredService<ISystemStateStore>().GetAsync("via-ef")));
            Assert.Equal(2, (await db.SystemState.CountAsync()));

            await tx.RollbackAsync();
        });

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.system_state")));

        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var db = sp.GetRequiredService<PlatformDbContext>();
            db.SystemState.Add(new SystemStateEntry { Key = "via-ef", Value = "1", UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            await sp.GetRequiredService<ISystemStateStore>().SetAsync("via-dapper", "1");
            await tx.CommitAsync();
        });

        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.system_state")));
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

            Assert.Equal(1, widget.Version);
            Assert.True(widget.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
            Assert.Equal(widget.CreatedAt, widget.UpdatedAt);
            Assert.NotEqual(Guid.Empty, creator);
        });

        // Two contexts load version 1; the first one wins, the second gets a concurrency conflict.
        await using var scopeA = Services.CreateAsyncScope();
        await using var scopeB = Services.CreateAsyncScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ProbeDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<ProbeDbContext>();
        var a = await dbA.Widgets.SingleAsync(widget => widget.Id == widgetId);
        var b = await dbB.Widgets.SingleAsync(widget => widget.Id == widgetId);

        a.Rename("from A");
        await dbA.SaveChangesAsync();
        Assert.Equal(2, a.Version);
        Assert.True(a.UpdatedAt >= a.CreatedAt);

        b.Rename("from B");
        var conflict = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
        Assert.Equal(ErrorCodes.VersionMismatch, Services.GetServices<IExceptionMapper>().Select(mapper => mapper.Map(conflict)).OfType<OpenPos.SharedKernel.Results.Error>().Single().Code);

        // If-Match: the client states the version it saw.
        await using var scopeC = Services.CreateAsyncScope();
        var dbC = scopeC.ServiceProvider.GetRequiredService<ProbeDbContext>();
        var c = await dbC.Widgets.SingleAsync(widget => widget.Id == widgetId);
        c.Rename("from C");
        dbC.SetExpectedVersion(c, 1);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbC.SaveChangesAsync());

        Assert.Equal("from A", (await ScalarAsync<string>("SELECT name FROM probe.widgets")));
        Assert.Equal(2, (await ScalarAsync<int>("SELECT version FROM probe.widgets")));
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

        Assert.Equal(userId, (await ScalarAsync<Guid>("SELECT created_by FROM probe.widgets")));

        // Outside HTTP there is no user, so the column stays empty.
        await WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ProbeDbContext>();
            db.Widgets.Add(Widget.Create("system"));
            await db.SaveChangesAsync();
        });
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM probe.widgets WHERE created_by IS NULL")));
    }
}
