// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>The seeding of the default plugin registry by the Integrations migrator.</summary>
[Collection(ApiCollection.Name)]
public sealed class IntegrationsMigratorTests(OpenPosFixture fixture) : WebhookTestBase(fixture)
{
    private const string Invalid = "-----BEGIN PUBLIC KEY-----\nAAAA\n-----END PUBLIC KEY-----\n";

    private Task MigrateAsync(string url, params string[] keys)
    {
        var settings = new Dictionary<string, string?> { ["Integrations:Plugins:DefaultRegistry:Url"] = url };
        for (var i = 0; i < keys.Length; i++)
        {
            settings[$"Integrations:Plugins:DefaultRegistry:TrustedKeys:{i}"] = keys[i];
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new IntegrationsModuleMigrator(configuration, NullLogger<IntegrationsModuleMigrator>.Instance).MigrateAsync(Fixture.ConnectionString, CancellationToken.None);
    }

    private Task<long> SourcesAsync(string url) => CountAsync("integrations.plugin_registry_sources", $"url = '{url}'");

    private static string NewUrl() => $"https://registry-{Guid.NewGuid():N}.example/index.json";

    private static string ValidKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportSubjectPublicKeyInfoPem();
    }

    [Fact]
    public async Task AnInvalidKeyForAnUnseededUrl_SeedsNothingWithoutFailing()
    {
        var url = NewUrl();

        await MigrateAsync(url, ValidKey(), Invalid);
        Assert.Equal(0, await SourcesAsync(url));
    }

    [Fact]
    public async Task AnInvalidKeyForAnAlreadySeededUrl_DoesNotBlockTheMigration()
    {
        var url = NewUrl();
        await MigrateAsync(url, ValidKey());

        await MigrateAsync(url, ValidKey(), Invalid);

        Assert.Equal(1, await SourcesAsync(url));
    }
}
