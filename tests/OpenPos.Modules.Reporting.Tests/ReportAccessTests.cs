// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

public sealed class ReportAccessTests
{
    private static readonly Guid BranchA = Guid.NewGuid();
    private static readonly Guid BranchB = Guid.NewGuid();

    private sealed class FixedScope(BranchScope scope) : IBranchScopeResolver
    {
        public Task<BranchScope> ResolveAsync(Guid userId, string permission, CancellationToken cancellationToken = default) => Task.FromResult(scope);
    }

    private static ICurrentActor Actor()
    {
        var actor = Substitute.For<ICurrentActor>();
        actor.UserId.Returns(Guid.NewGuid());
        return actor;
    }

    private static ReportAccess For(BranchScope scope) => new(new FixedScope(scope), Actor());

    [Theory]
    [InlineData("margin", PermissionCodes.ReportsMarginRead)]
    [InlineData("inventory-valuation", PermissionCodes.ReportsInventoryRead)]
    [InlineData("sales", null)]
    [InlineData("payments", null)]
    [InlineData("audit", null)]
    [InlineData("export-all", null)]
    public void ReadPermissionOf_MapsOnlySensitiveReports(string report, string? expected) =>
        Assert.Equal(expected, ReportAccess.ReadPermissionOf(report));

    [Fact]
    public async Task NoAccessAtAll_IsForbidden()
    {
        var result = await For(new BranchScope(false, [])).EnsureStillAllowedAsync(PermissionCodes.ReportsMarginRead, null);

        Assert.True(result.IsFailure);
        Assert.Equal(ReportingErrors.NoBranchAccess(PermissionCodes.ReportsMarginRead).Detail, result.Error.Detail);
    }

    [Fact]
    public async Task AllBranchesJob_NeedsAnAllBranchesScope()
    {
        Assert.True((await For(BranchScope.Everything).EnsureStillAllowedAsync(PermissionCodes.ReportsMarginRead, null)).IsSuccess);
        var restricted = await For(new BranchScope(false, [BranchA])).EnsureStillAllowedAsync(PermissionCodes.ReportsMarginRead, null);

        Assert.True(restricted.IsFailure);
        Assert.Equal(ReportingErrors.BranchNotAllowed(PermissionCodes.ReportsMarginRead).Detail, restricted.Error.Detail);
    }

    [Fact]
    public async Task BranchJob_NeedsEveryBranchCovered()
    {
        var scope = new BranchScope(false, [BranchA]);

        Assert.True((await For(scope).EnsureStillAllowedAsync(PermissionCodes.ReportsInventoryRead, [BranchA])).IsSuccess);
        Assert.True((await For(scope).EnsureStillAllowedAsync(PermissionCodes.ReportsInventoryRead, [BranchA, BranchB])).IsFailure);
        Assert.True((await For(BranchScope.Everything).EnsureStillAllowedAsync(PermissionCodes.ReportsInventoryRead, [BranchA, BranchB])).IsSuccess);
    }
}
