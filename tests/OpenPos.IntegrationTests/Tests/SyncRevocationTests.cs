// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>ADR 0017 §12: a terminal revoked while its batch is being applied stops the batch, and the revocation never waits for the whole batch.</summary>
public sealed class SyncRevocationTests(OpenPosFixture fixture) : SyncTestBase(fixture)
{
    /// <summary>Lets a test act right before the Nth operation of a batch takes the terminal row (its transaction is open, nothing else was done).</summary>
    private sealed class LockHook
    {
        public int Calls;

        public Func<int, Task>? Before { get; set; }

        /// <summary>Runs once the terminal row is share-locked and the terminal is known to be active.</summary>
        public Func<int, Task>? After { get; set; }
    }

    private sealed class HookedTerminalDirectory(ITerminalDirectory inner, LockHook hook) : ITerminalDirectory
    {
        public Task<TerminalInfo?> ResolveByDeviceTokenAsync(string deviceToken, CancellationToken cancellationToken = default) => inner.ResolveByDeviceTokenAsync(deviceToken, cancellationToken);

        public Task<TerminalInfo?> GetAsync(Guid terminalId, CancellationToken cancellationToken = default) => inner.GetAsync(terminalId, cancellationToken);

        public async Task<bool> LockActiveAsync(Guid terminalId, CancellationToken cancellationToken = default)
        {
            var call = Interlocked.Increment(ref hook.Calls);
            if (hook.Before is { } before)
            {
                await before(call);
            }

            var active = await inner.LockActiveAsync(terminalId, cancellationToken);
            if (active && hook.After is { } after)
            {
                await after(call);
            }

            return active;
        }
    }

    private WebApplicationFactory<Program> Hooked(LockHook hook) =>
        Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var original = services.Last(descriptor => descriptor.ServiceType == typeof(ITerminalDirectory));
            services.Remove(original);
            services.AddScoped<ITerminalDirectory>(sp => new HookedTerminalDirectory(
                (ITerminalDirectory)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!)),
                hook));
        }));

    private static async Task<HttpResponseMessage> PushWithAsync(HttpClient client, Rig rig, params object[] operations)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sync/push") { Content = JsonContent.Create(new { terminal_id = rig.TerminalId, operations }, options: Json) };
        request.Headers.Add(DeviceTokenHeader, rig.Token);
        return await client.SendAsync(request);
    }

    private Task<long> RecordedAsync(Guid opId) => ScalarAsync<long>("SELECT count(*) FROM sync.sync_operations WHERE op_id = @id", ("id", opId));

    private static object CashIn(Rig rig, Guid opId, DateTimeOffset at) =>
        Op(opId, "cash.movement_offline", new { movement = new { id = Guid.NewGuid(), cash_session_id = rig.SessionId, type = "CASH_IN", amount = M(1000), reason = "FLOAT_IN", note = "x" } }, at);

    [Fact]
    public async Task Push_ATerminalRevokedBetweenTwoOperations_AppliesOnlyTheFirstAndAnswers401()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var hook = new LockHook { Before = async call => { if (call == 2) { Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/terminals/{rig.TerminalId}/revoke", null)).StatusCode); } } };
        using var factory = Hooked(hook);
        using var client = factory.CreateClient();
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        var ids = Enumerable.Range(0, 3).Select(index => OpIdAt(start.AddSeconds(index))).ToArray();

        var response = await PushWithAsync(client, rig, ids.Select((id, index) => SimpleSaleOp(rig, id, $"OFF-R-{index}")).ToArray());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(1, await SalesCountAsync());
        Assert.Equal(1, await RecordedAsync(ids[0]));
        Assert.Equal(0, await RecordedAsync(ids[1]));
        Assert.Equal(0, await RecordedAsync(ids[2]));
        Assert.Equal(2, hook.Calls);
    }

    [Fact]
    public async Task Push_ACashMovementAfterTheRevocation_IsNotApplied()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var hook = new LockHook { Before = async call => { if (call == 2) { await admin.PostAsync($"/api/v1/terminals/{rig.TerminalId}/revoke", null); } } };
        using var factory = Hooked(hook);
        using var client = factory.CreateClient();
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        var sale = OpIdAt(start);
        var movement = OpIdAt(start.AddSeconds(1));
        var movementsBefore = await CountAsync("cash.cash_movements");

        var response = await PushWithAsync(client, rig, SimpleSaleOp(rig, sale, "OFF-R-9"), CashIn(rig, movement, start.AddSeconds(1)));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(1, await RecordedAsync(sale));
        Assert.Equal(0, await RecordedAsync(movement));
        Assert.Equal(movementsBefore, await CountAsync("cash.cash_movements"));
    }

    [Fact]
    public async Task Revoke_WhileABatchIsBetweenOperations_DoesNotWaitForTheBatch()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hook = new LockHook
        {
            Before = async call =>
            {
                if (call == 2)
                {
                    paused.SetResult();
                    await resume.Task;
                }
            },
        };
        using var factory = Hooked(hook);
        using var client = factory.CreateClient();
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        var second = OpIdAt(start.AddSeconds(1));

        var push = PushWithAsync(client, rig, SimpleSaleOp(rig, OpIdAt(start), "OFF-R-5"), SimpleSaleOp(rig, second, "OFF-R-6"));
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(20));

        var revoke = await admin.PostAsync($"/api/v1/terminals/{rig.TerminalId}/revoke", null).WaitAsync(TimeSpan.FromSeconds(3));
        resume.SetResult();
        var response = await push;

        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, await RecordedAsync(second));
    }

    [Fact]
    public async Task DeactivateRegister_WhileAnOperationHoldsItsTerminalAndNeedsATicketNumber_DoesNotDeadlock()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        await CloseSessionAsync(rig.Cashier.Client, rig.SessionId, Fondo);
        var register = await ReadAsync(await admin.GetAsync($"/api/v1/registers/{rig.Cashier.RegisterId}"));
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hook = new LockHook { After = async _ => { paused.TrySetResult(); await resume.Task; } };
        using var factory = Hooked(hook);
        using var client = factory.CreateClient();

        // A sale with a provisional number allocates the next ticket number of the register (register row FOR UPDATE) after the terminal row was share-locked.
        var push = PushWithAsync(client, rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-4)), "OFF-D-9"));
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/registers/{rig.Cashier.RegisterId}/deactivate") { Content = JsonContent.Create(new { }, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{register["version"]!.GetValue<int>()}\"");
        var deactivation = admin.SendAsync(request);
        await Task.Delay(TimeSpan.FromSeconds(2));
        resume.SetResult();

        var pushed = await push.WaitAsync(TimeSpan.FromSeconds(30));
        var deactivated = await deactivation.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.Equal(HttpStatusCode.OK, pushed.StatusCode);
        Assert.Equal("APPLIED", StatusOf(await ReadAsync(pushed), 0));
        Assert.Equal("REVOKED", await ScalarAsync<string>("SELECT status FROM organization.terminals WHERE id = @id", ("id", rig.TerminalId)));
    }

    [Fact]
    public async Task Push_ANormalBatch_StillAppliesEveryOperation()
    {
        var rig = await NewRigAsync();
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);

        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(start), "OFF-R-7"), CashIn(rig, OpIdAt(start.AddSeconds(1)), start.AddSeconds(1)));

        Assert.Equal("APPLIED", StatusOf(response, 0));
        Assert.Equal("APPLIED", StatusOf(response, 1));
    }
}
