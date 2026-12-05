// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class WebhookSubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static WebhookSubscription Create(params string[] types) =>
        WebhookSubscription.Create(Guid.CreateVersion7(), "https://example.com/hook", "d", types.Length == 0 ? ["sale.completed"] : types, "enc-1").Value;

    [Fact]
    public void Create_StartsActiveWithTheSecretAndNoFailures()
    {
        var subscription = Create();

        Assert.Equal(WebhookStatus.Active, subscription.Status);
        Assert.Equal("enc-1", subscription.SecretEncrypted);
        Assert.Equal(0, subscription.ConsecutiveFailures);
        Assert.Null(subscription.OwnerPluginId);
    }

    [Fact]
    public void Create_TrimsAndDeduplicatesTheEventTypes()
    {
        var subscription = Create(" sale.completed ", "sale.completed", "customer.*");

        Assert.Equal(["sale.completed", "customer.*"], subscription.EventTypes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Create_WithTooFewOrTooManyEventTypes_Fails(int count)
    {
        var types = Enumerable.Range(0, count).Select(index => $"type{index}.x").ToArray();

        var result = WebhookSubscription.Create(Guid.CreateVersion7(), "https://example.com/hook", null, types, "enc");

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
    }

    [Fact]
    public void Create_WithALongDescription_Fails()
    {
        var result = WebhookSubscription.Create(Guid.CreateVersion7(), "https://example.com/hook", new string('d', 201), ["*"], "enc");

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Receives_OnlyWhenActiveAndAPatternMatches()
    {
        var subscription = Create("sale.*");

        Assert.True(subscription.Receives("sale.completed"));
        Assert.False(subscription.Receives("customer.created"));

        subscription.Update(new WebhookPatch(null, null, null, "DISABLED"), out _);

        Assert.False(subscription.Receives("sale.completed"));
    }

    [Fact]
    public void Update_ReportsTheFieldsThatChanged()
    {
        var subscription = Create();

        var result = subscription.Update(new WebhookPatch("https://example.com/new", "d", ["sale.*"], "ACTIVE"), out var changed);

        Assert.True(result.IsSuccess);
        Assert.Equal(["url", "event_types"], changed);
    }

    [Fact]
    public void Update_WithAnInvalidStatus_FailsAndChangesNothing()
    {
        var subscription = Create();

        var result = subscription.Update(new WebhookPatch("https://example.com/new", null, null, "SUSPENDED"), out _);

        Assert.True(result.IsFailure);
        Assert.Equal("https://example.com/hook", subscription.Url);
    }

    [Fact]
    public void Update_ReactivatingASuspendedWebhook_ResetsTheFailureCounter()
    {
        var subscription = Create();
        typeof(WebhookSubscription).GetProperty(nameof(WebhookSubscription.Status))!.SetValue(subscription, WebhookStatus.Suspended);
        typeof(WebhookSubscription).GetProperty(nameof(WebhookSubscription.ConsecutiveFailures))!.SetValue(subscription, 50);

        subscription.Update(new WebhookPatch(null, null, null, "ACTIVE"), out var changed);

        Assert.Equal(WebhookStatus.Active, subscription.Status);
        Assert.Equal(0, subscription.ConsecutiveFailures);
        Assert.Equal(["status"], changed);
    }

    [Fact]
    public void RotateSecret_KeepsThePreviousOneFor24Hours()
    {
        var subscription = Create();

        subscription.RotateSecret("enc-2", Now);

        Assert.Equal("enc-2", subscription.SecretEncrypted);
        Assert.Equal("enc-1", subscription.PreviousSecretEncrypted);
        Assert.Equal(Now.AddHours(24), subscription.PreviousSecretExpiresAt);
    }

    [Fact]
    public void Delete_IsLogical()
    {
        var subscription = Create();

        subscription.Delete(Now);

        Assert.True(subscription.IsDeleted);
        Assert.False(subscription.Receives("sale.completed"));
    }
}
