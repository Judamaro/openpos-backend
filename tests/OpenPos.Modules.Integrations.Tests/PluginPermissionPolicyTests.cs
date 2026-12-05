// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class PluginPermissionPolicyTests
{
    [Theory]
    [InlineData("plugins.manage")]
    [InlineData("roles.manage")]
    [InlineData("users.create")]
    [InlineData("users.update")]
    [InlineData("system.keys.manage")]
    [InlineData("integrations.webhooks.manage")]
    [InlineData("integrations.api_keys.manage")]
    public void IsEscalating_TheBlacklistedPermissions_AreRefused(string permission) => Assert.True(PluginPermissionPolicy.IsEscalating(permission));

    [Theory]
    [InlineData("reports.sales.read")]
    [InlineData("catalog.read")]
    [InlineData("sales.create")]
    public void IsEscalating_OrdinaryPermissions_AreAccepted(string permission) => Assert.False(PluginPermissionPolicy.IsEscalating(permission));

    [Fact]
    public void Denied_ListsTheEscalatingAndTheUnknownPermissions()
    {
        var denied = PluginPermissionPolicy.Denied(["catalog.read", "roles.manage", "sales.read", "integrations.webhooks.manage", "roles.manage"]);

        Assert.Equal(["integrations.webhooks.manage", "roles.manage", "sales.read"], denied);
    }

    [Fact]
    public void Denied_EveryPermissionOfTheCatalogExceptTheBlacklist_IsAcceptable() =>
        Assert.Empty(PluginPermissionPolicy.Denied(PermissionCodes.All.Where(code => !PluginPermissionPolicy.IsEscalating(code))));

    [Fact]
    public void Difference_ReportsWhatIsMissingAndWhatIsExtra()
    {
        var errors = PluginPermissionPolicy.Difference(["a.read", "b.read"], ["b.read", "c.read"]);

        Assert.Collection(
            errors,
            error => Assert.Equal(("missing_permission", true), (error.Code, error.Message.Contains("'a.read'", StringComparison.Ordinal))),
            error => Assert.Equal(("unrequested_permission", true), (error.Code, error.Message.Contains("'c.read'", StringComparison.Ordinal))));
    }

    [Fact]
    public void Difference_TheSameSetInAnyOrder_IsEmpty() => Assert.Empty(PluginPermissionPolicy.Difference(["a", "b"], ["b", "a"]));

    [Fact]
    public void Difference_NoApprovals_ReportsEverythingMissing() => Assert.Single(PluginPermissionPolicy.Difference(["a"], null));
}
