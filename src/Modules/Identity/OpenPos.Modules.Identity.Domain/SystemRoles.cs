// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using static OpenPos.SharedKernel.PermissionCodes;

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Numeric limits of a role (spec CFG-02 RN-7). A null value means unlimited.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(RoleLimitValuesJsonConverter))]
public sealed record RoleLimitValues(decimal? MaxDiscountPercent, decimal? MaxVoidAmount)
{
    public static RoleLimitValues Unlimited { get; } = new(null, null);
}

public sealed record SystemRoleDefinition(Guid Id, string Code, string Name, IReadOnlyCollection<string> Permissions, RoleLimitValues Limits);

/// <summary>
/// The system roles of spec Annex A as data, the single place where the role to permission mapping is written. The seeder
/// creates the roles from it; <c>admin</c> always holds every permission of the catalog (including those added by later phases).
/// </summary>
public static class SystemRoles
{
    public const string AdminCode = "admin";
    public const string SupervisorCode = "supervisor";
    public const string CashierCode = "cajero";

    public static readonly Guid AdminId = Guid.Parse("01990000-0000-7000-8000-000000000001");
    public static readonly Guid SupervisorId = Guid.Parse("01990000-0000-7000-8000-000000000002");
    public static readonly Guid CashierId = Guid.Parse("01990000-0000-7000-8000-000000000003");

    private static readonly string[] SupervisorExcluded =
    [
        // Everything of Annex A except what the table withholds from supervisors.
        SettingsBusinessUpdate, SettingsTaxesManage, SettingsBranchesManage, SettingsPaymentsManage, SettingsPrintingManage, SettingsSecurityManage,
        UsersCreate, UsersUpdate, RolesRead, RolesManage,
        CustomersDelete,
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
        CustomersRead, CustomersCreate,
    ];

    public static SystemRoleDefinition Admin { get; } =
        new(AdminId, AdminCode, "Administrator", PermissionCodes.All, RoleLimitValues.Unlimited);

    public static SystemRoleDefinition Supervisor { get; } =
        new(SupervisorId, SupervisorCode, "Supervisor", PermissionCodes.All.Where(p => !SupervisorExcluded.Contains(p)).ToList(), new RoleLimitValues(30m, null));

    public static SystemRoleDefinition Cashier { get; } =
        new(CashierId, CashierCode, "Cashier", CashierPermissions, new RoleLimitValues(5m, 0m));

    public static IReadOnlyList<SystemRoleDefinition> All { get; } = [Admin, Supervisor, Cashier];
}
