// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>
/// The system roles of spec Annex A as data, the single place where the role to permission mapping is written. The seeder
/// creates the roles from it; <c>admin</c> always holds every permission of the catalog (including those added by later phases).
/// </summary>
public static class SystemRoles
{
    /// <summary>Code of the administrator role.</summary>
    public const string AdminCode = "admin";
    /// <summary>Code of the supervisor role.</summary>
    public const string SupervisorCode = "supervisor";
    /// <summary>Code of the cashier role.</summary>
    public const string CashierCode = "cajero";

    /// <summary>Fixed identifier of the administrator role.</summary>
    public static readonly Guid AdminId = Guid.Parse("01990000-0000-7000-8000-000000000001");
    /// <summary>Fixed identifier of the supervisor role.</summary>
    public static readonly Guid SupervisorId = Guid.Parse("01990000-0000-7000-8000-000000000002");
    /// <summary>Fixed identifier of the cashier role.</summary>
    public static readonly Guid CashierId = Guid.Parse("01990000-0000-7000-8000-000000000003");

    private static readonly string[] SupervisorExcluded =
    [
        // Everything of Annex A except what the table withholds from supervisors.
        SettingsBusinessUpdate, SettingsTaxesManage, SettingsBranchesManage, SettingsPaymentsManage, SettingsPrintingManage, SettingsSecurityManage,
        UsersCreate, UsersUpdate, RolesRead, RolesManage,
        CustomersDelete,
        CashSessionRelease,
        ReportsMarginRead,
        FiscalManage,
        IntegrationsApiKeysManage, IntegrationsWebhooksManage, PluginsManage,
        AuditExport, SystemBackupsManage, SystemKeysManage, SystemDataExportAll,
    ];

    private static readonly string[] CashierPermissions =
    [
        CatalogRead, PosCatalogRead,
        InventoryRead,
        SalesCreate, SalesDiscountApply,
        CashSessionOpen, CashSessionClose, CashSessionUseShared, CashSessionReadOwn, CashMovementCreate,
        CustomersRead, CustomersCreate, CustomersCreditPayment,
    ];

    /// <summary>Gets the administrator role: every permission of the catalog and no limits.</summary>
    public static SystemRoleDefinition Admin { get; } =
        new(AdminId, AdminCode, "Administrator", PermissionCodes.All, RoleLimitValues.Unlimited);

    /// <summary>Gets the supervisor role: every permission except those Annex A withholds, with a 30% discount limit.</summary>
    public static SystemRoleDefinition Supervisor { get; } =
        new(SupervisorId, SupervisorCode, "Supervisor", PermissionCodes.All.Where(code => !SupervisorExcluded.Contains(code)).ToList(), new RoleLimitValues(30m, null));

    /// <summary>Gets the cashier role: the point-of-sale permissions, with a 5% discount limit and no voids.</summary>
    public static SystemRoleDefinition Cashier { get; } =
        new(CashierId, CashierCode, "Cashier", CashierPermissions, new RoleLimitValues(5m, 0m));

    /// <summary>Gets the three system roles.</summary>
    public static IReadOnlyList<SystemRoleDefinition> All { get; } = [Admin, Supervisor, Cashier];
}
