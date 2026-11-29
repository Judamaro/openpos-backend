// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>SEG-01 RN-1 and Annex A: every sensitive (star) permission of the catalog is always audited, so each one needs at least one audited action.</summary>
public sealed class SensitivePermissionAuditTests
{
    /// <summary>
    /// Reviewed list of the sensitive permissions whose feature does not exist yet (phase 2 of the roadmap): they cannot be audited because nothing uses
    /// them. Every entry says why. The first test fails when a permission becomes audited without leaving this list, so the list cannot go stale; the second
    /// fails when a new sensitive permission appears that is neither audited nor listed here.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> NotImplementedYet = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [PermissionCodes.InventoryCountApprove] = "INV-04 physical counts (phase 2)",
        [PermissionCodes.CustomersCreditManage] = "CLI-04 customer store credit (phase 2)",
        [PermissionCodes.PurchasingReceiptsOverReceive] = "COM-02 purchase receipts (phase 2)",
        [PermissionCodes.PluginsManage] = "API-03 out-of-process plugins (phase 2)",
        [PermissionCodes.SystemKeysManage] = "SEG-04 field-level encryption keys (phase 3)",
    };

    private static HashSet<string> AuditedPermissions() =>
        [.. Architecture.Modules
            .SelectMany(moduleAssembly => Architecture.SafeTypes(moduleAssembly.Assembly))
            .SelectMany(type => type.GetCustomAttributes(typeof(AuditedAttribute), inherit: false).Cast<AuditedAttribute>())
            .Select(attribute => attribute.Permission)];

    [Fact]
    public void SensitivePermissions_OfTheCatalog_AreEitherAuditedOrListedAsNotImplementedYet()
    {
        var audited = AuditedPermissions();

        var uncovered = PermissionCodes.Sensitive
            .Where(permission => !audited.Contains(permission) && !NotImplementedYet.ContainsKey(permission))
            .Order()
            .ToList();

        Assert.True(uncovered.Count == 0, $"Sensitive permissions without an [Audited] action (add the attribute to the command, or review the list of unimplemented features): {string.Join(", ", uncovered)}");
    }

    [Fact]
    public void NotImplementedYetList_OnlyHoldsSensitivePermissionsThatAreStillUnaudited()
    {
        var audited = AuditedPermissions();

        var stale = NotImplementedYet.Keys.Where(permission => !PermissionCodes.Sensitive.Contains(permission) || audited.Contains(permission)).Order().ToList();

        Assert.True(stale.Count == 0, $"Remove from the list (no longer sensitive or now audited): {string.Join(", ", stale)}");
    }

    [Fact]
    public void AuditedAttributes_Always_NameAPermissionOfTheCatalog()
    {
        var unknown = AuditedPermissions().Where(permission => !PermissionCodes.All.Contains(permission)).ToList();

        Assert.True(unknown.Count == 0, $"Unknown permission in [Audited]: {string.Join(", ", unknown)}");
    }

    [Fact]
    public void SensitivePermissions_Always_ExistInTheCatalogOfAnnexA() =>
        Assert.All(PermissionCodes.Sensitive, permission => Assert.Contains(permission, PermissionCodes.All));
}
