// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-03: <see cref="IPluginHookInvoker"/>: blocking hooks fail with PLUGIN_HOOK_TIMEOUT and five consecutive timeouts put the plugin in ERROR.</summary>
[Collection(ApiCollection.Name)]
public sealed class PluginHookTests(OpenPosFixture fixture) : PluginTestBase(fixture)
{
    private const string BlockingPing = """{ "Diagnostics": { "ping": { "blocking": true } } }""";

    private async Task<(HttpClient Admin, HelloPluginState Hello)> InstalledAsync(string hooks)
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var (hello, baseUrl) = await StartHelloAsync();
        registry.Publish(TestPluginRegistry.Manifest(hooks: hooks));
        await InstallAsync(admin, InstallBody(sourceId, baseUrl), hello);
        return (admin, hello);
    }

    private Task<Result<HookResult>> InvokeAsync(string contract = "Diagnostics") =>
        Services.GetRequiredService<IPluginHookInvoker>().InvokeAsync(contract, "ping", "{}");

    [Fact]
    public async Task Invoke_WithoutAnyProvider_ReportsNoProvider()
    {
        await CompleteSetupAsync();

        var result = await InvokeAsync("PaymentProvider");

        Assert.True(result.IsSuccess);
        Assert.Equal(HookStatus.NoProvider, result.Value.Status);
    }

    [Fact]
    public async Task Invoke_AnImplementedHook_ReturnsTheAnswerOfThePlugin()
    {
        var (_, hello) = await InstalledAsync(BlockingPing);

        var result = await InvokeAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(HookStatus.Succeeded, result.Value.Status);
        Assert.Equal(HelloId, result.Value.PluginId);
        Assert.Contains(hello.Received, request => request is { Kind: "hook" });
    }

    [Fact]
    public async Task Invoke_ABlockingHookThatTimesOut_FailsWithPluginHookTimeout_AndTheFifthConsecutiveTimeoutPutsThePluginInError()
    {
        var (admin, hello) = await InstalledAsync(BlockingPing);
        hello.PingDelay = TimeSpan.FromSeconds(4);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var result = await InvokeAsync();
            Assert.True(result.IsFailure);
            Assert.Equal("PLUGIN_HOOK_TIMEOUT", result.Error.Code);
            Assert.Equal(attempt, await ScalarAsync<int>("SELECT consecutive_hook_timeouts FROM integrations.plugins"));
        }

        Assert.Equal("ERROR", await StatusOf(admin));
        Assert.Equal(1, await AuditCountAsync("integrations.plugin.failed"));
        Assert.Equal("ACTIVE", (await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/enable")))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Invoke_ASuccessfulCall_ResetsTheTimeoutCounter()
    {
        var (_, hello) = await InstalledAsync(BlockingPing);
        hello.PingDelay = TimeSpan.FromSeconds(4);
        await InvokeAsync();
        Assert.Equal(1, await ScalarAsync<int>("SELECT consecutive_hook_timeouts FROM integrations.plugins"));
        hello.PingDelay = TimeSpan.Zero;

        await InvokeAsync();

        Assert.Equal(0, await ScalarAsync<int>("SELECT consecutive_hook_timeouts FROM integrations.plugins"));
    }

    [Fact]
    public async Task Invoke_ANonBlockingHookThatTimesOut_IsReportedInTheResultInsteadOfFailing()
    {
        var (_, hello) = await InstalledAsync("""{ "Diagnostics": { "ping": { "blocking": false } } }""");
        hello.PingDelay = TimeSpan.FromSeconds(4);

        var result = await InvokeAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(HookStatus.TimedOut, result.Value.Status);
    }

    [Fact]
    public async Task Invoke_ATimeoutOfAnInstallationThatWasReinstalledMeanwhile_DoesNotCountOnTheNewOne()
    {
        var (_, hello) = await InstalledAsync(BlockingPing);
        hello.PingDelay = TimeSpan.FromSeconds(4);
        var call = InvokeAsync();
        await WaitForHookAsync(hello);
        await ExecuteSqlAsync("UPDATE integrations.plugins SET installed_at = installed_at + interval '1 minute'");

        var result = await call;

        Assert.True(result.IsFailure);
        Assert.Equal("PLUGIN_HOOK_TIMEOUT", result.Error.Code);
        Assert.Equal(0, await ScalarAsync<int>("SELECT consecutive_hook_timeouts FROM integrations.plugins"));
    }

    [Fact]
    public async Task Invoke_ASuccessOfAnInstallationThatWasReinstalledMeanwhile_DoesNotResetTheNewCounter()
    {
        var (_, hello) = await InstalledAsync(BlockingPing);
        hello.PingDelay = TimeSpan.FromSeconds(1);
        var call = InvokeAsync();
        await WaitForHookAsync(hello);
        await ExecuteSqlAsync("UPDATE integrations.plugins SET installed_at = installed_at + interval '1 minute', consecutive_hook_timeouts = 2");

        var result = await call;

        Assert.True(result.IsSuccess);
        Assert.Equal(2, await ScalarAsync<int>("SELECT consecutive_hook_timeouts FROM integrations.plugins"));
    }

    [Fact]
    public async Task Invoke_ABlockingSuccess_ResetsACounterThatGrewAfterTheProviderWasRead()
    {
        var (_, hello) = await InstalledAsync(BlockingPing);
        hello.PingDelay = TimeSpan.FromSeconds(1);
        var call = InvokeAsync();
        await WaitForHookAsync(hello);
        await ExecuteSqlAsync("UPDATE integrations.plugins SET consecutive_hook_timeouts = 3");

        var result = await call;

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await ScalarAsync<int>("SELECT consecutive_hook_timeouts FROM integrations.plugins"));
    }

    private static async Task WaitForHookAsync(HelloPluginState hello)
    {
        for (var i = 0; i < 100 && !hello.Received.Any(request => request.Kind == "hook"); i++)
        {
            await Task.Delay(50);
        }

        Assert.Contains(hello.Received, request => request.Kind == "hook");
    }
}
