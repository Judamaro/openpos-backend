// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class WebhookUrlValidatorTests
{
    private static WebhookUrlValidator Create(bool allowPrivate = false, bool allowHttp = false, string environment = "Production")
    {
        var options = Substitute.For<IOptionsMonitor<IntegrationsOptions>>();
        options.CurrentValue.Returns(new IntegrationsOptions { AllowPrivateNetworks = allowPrivate, AllowInsecureHttp = allowHttp });
        var host = Substitute.For<IHostEnvironment>();
        host.EnvironmentName.Returns(environment);
        return new WebhookUrlValidator(new OutboundNetworkPolicy(options, host));
    }

    [Theory]
    [InlineData("https://127.0.0.1/hook")]
    [InlineData("https://10.0.0.5/hook")]
    [InlineData("https://192.168.1.10:8443/hook")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://[::1]/hook")]
    [InlineData("https://[::ffff:127.0.0.1]/hook")]
    [InlineData("https://0.0.0.0/hook")]
    public async Task ValidateAsync_WithABlockedAddress_ReturnsWebhookUrlInvalid(string url)
    {
        var result = await Create().ValidateAsync(url, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.WebhookUrlInvalid, result.Error.Code);
    }

    [Fact]
    public async Task ValidateAsync_WithAPublicAddress_Succeeds()
    {
        var result = await Create().ValidateAsync("https://8.8.8.8/hook", CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task ValidateAsync_WithPrivateNetworksAllowed_AcceptsLoopback()
    {
        var result = await Create(allowPrivate: true).ValidateAsync("https://127.0.0.1/hook", CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task ValidateAsync_WithAnUnresolvableHost_ReturnsWebhookUrlInvalid()
    {
        var result = await Create().ValidateAsync("https://no-such-host.invalid/hook", CancellationToken.None);

        Assert.Equal(ErrorCodes.WebhookUrlInvalid, result.Error.Code);
    }

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Staging", false)]
    [InlineData("Development", true)]
    [InlineData("Testing", true)]
    public async Task ValidateAsync_InsecureHttp_IsOnlyHonoredOutsideProduction(string environment, bool accepted)
    {
        var result = await Create(allowPrivate: true, allowHttp: true, environment: environment).ValidateAsync("http://127.0.0.1:5000/hook", CancellationToken.None);

        Assert.Equal(accepted, result.IsSuccess);
    }

    [Fact]
    public async Task ValidateAsync_WithCredentialsOrWrongScheme_ReturnsWebhookUrlInvalid()
    {
        Assert.Equal(ErrorCodes.WebhookUrlInvalid, (await Create().ValidateAsync("https://u:p@8.8.8.8/hook", CancellationToken.None)).Error.Code);
        Assert.Equal(ErrorCodes.WebhookUrlInvalid, (await Create().ValidateAsync("http://8.8.8.8/hook", CancellationToken.None)).Error.Code);
    }
}
