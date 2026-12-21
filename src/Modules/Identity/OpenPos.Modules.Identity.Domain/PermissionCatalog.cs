// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>The permission catalog as data: module and description of every code of <see cref="PermissionCodes"/>.</summary>
public static class PermissionCatalog
{
    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.Ordinal)
    {
        [PermissionCodes.SettingsBusinessRead] = "Read the business settings",
        [PermissionCodes.SettingsBusinessUpdate] = "Update the business settings and logo",
        [PermissionCodes.SettingsTaxesManage] = "Manage tax rates and profiles",
        [PermissionCodes.SettingsBranchesManage] = "Manage branches, registers and terminals",
        [PermissionCodes.SettingsPaymentsManage] = "Manage payment methods",
        [PermissionCodes.SettingsPrintingManage] = "Manage printers and ticket templates",
        [PermissionCodes.SettingsSecurityManage] = "Manage password and lockout policies",
        [PermissionCodes.UsersRead] = "Read users",
        [PermissionCodes.UsersCreate] = "Create users",
        [PermissionCodes.UsersUpdate] = "Update, disable and reset users",
        [PermissionCodes.RolesRead] = "Read roles and permissions",
        [PermissionCodes.RolesManage] = "Create, edit and delete roles",
        [PermissionCodes.CatalogRead] = "Read the catalog",
        [PermissionCodes.CatalogCategoriesManage] = "Manage categories",
        [PermissionCodes.CatalogProductsCreate] = "Create products",
        [PermissionCodes.CatalogProductsUpdate] = "Update products",
        [PermissionCodes.CatalogPricesUpdate] = "Change product prices and costs",
        [PermissionCodes.CatalogImport] = "Import products from CSV",
        [PermissionCodes.CatalogExport] = "Export products to CSV",
        [PermissionCodes.PosCatalogRead] = "Search the catalog at the point of sale",
        [PermissionCodes.InventoryRead] = "Read stock",
        [PermissionCodes.InventoryAdjust] = "Adjust stock",
        [PermissionCodes.InventoryAdjustApprove] = "Approve stock adjustments above the threshold",
        [PermissionCodes.InventorySettingsUpdate] = "Update inventory settings",
        [PermissionCodes.InventoryCountApprove] = "Approve physical counts",
        [PermissionCodes.InventoryTransferDispatch] = "Dispatch stock transfers",
        [PermissionCodes.InventoryTransferReceive] = "Receive stock transfers",
        [PermissionCodes.SalesCreate] = "Create sales",
        [PermissionCodes.SalesPriceOverride] = "Override the price of a sale line",
        [PermissionCodes.SalesDiscountApply] = "Apply discounts within the role limit",
        [PermissionCodes.SalesDiscountApplyAboveLimit] = "Apply discounts above the role limit",
        [PermissionCodes.SalesLineRemoveAfterPrint] = "Remove a line after the ticket was printed",
        [PermissionCodes.SalesVoid] = "Void a sale",
        [PermissionCodes.SalesVoidClosedSession] = "Void a sale of a closed cash session",
        [PermissionCodes.SalesLayawayCancel] = "Cancel a layaway and refund what was paid",
        [PermissionCodes.SalesReceiptReprint] = "Reprint tickets",
        [PermissionCodes.CashSessionOpen] = "Open a cash session",
        [PermissionCodes.CashSessionClose] = "Close a cash session",
        [PermissionCodes.CashSessionUseShared] = "Sell on a cash session opened by someone else",
        [PermissionCodes.CashSessionReadOwn] = "Read own cash sessions",
        [PermissionCodes.CashSessionRelease] = "Release a cash session so another cashier can take it, without closing it",
        [PermissionCodes.CashMovementCreate] = "Register cash in and out movements",
        [PermissionCodes.CashMovementApprove] = "Approve cash movements",
        [PermissionCodes.CashDifferenceApprove] = "Approve cash differences",
        [PermissionCodes.CustomersRead] = "Read customers",
        [PermissionCodes.CustomersCreate] = "Create customers",
        [PermissionCodes.CustomersUpdate] = "Update customers",
        [PermissionCodes.CustomersDelete] = "Delete or anonymize customers",
        [PermissionCodes.CustomersHistoryRead] = "Read purchase history of customers",
        [PermissionCodes.CustomersCreditManage] = "Manage customer credit",
        [PermissionCodes.CustomersCreditPayment] = "Record payments on customer credit accounts",
        [PermissionCodes.PurchasingSuppliersRead] = "Read suppliers",
        [PermissionCodes.PurchasingSuppliersManage] = "Manage suppliers",
        [PermissionCodes.PurchasingOrdersManage] = "Create, edit, cancel and close purchase orders",
        [PermissionCodes.PurchasingOrdersApprove] = "Approve purchase orders",
        [PermissionCodes.PurchasingReceiptsCreate] = "Create purchase receipts",
        [PermissionCodes.PurchasingReceiptsPost] = "Post purchase receipts",
        [PermissionCodes.PurchasingReceiptsOverReceive] = "Receive more than ordered",
        [PermissionCodes.PurchasingReceiptsDirect] = "Receive goods without a purchase order",
        [PermissionCodes.ReportsSalesRead] = "Read sales reports",
        [PermissionCodes.ReportsCashRead] = "Read cash reports",
        [PermissionCodes.ReportsDashboardRead] = "Read the dashboard",
        [PermissionCodes.ReportsMarginRead] = "Read margin reports",
        [PermissionCodes.ReportsInventoryRead] = "Read inventory reports",
        [PermissionCodes.ReportsExport] = "Export reports",
        [PermissionCodes.MarketingCouponsManage] = "Manage coupons",
        [PermissionCodes.FiscalRead] = "Read fiscal configuration",
        [PermissionCodes.FiscalManage] = "Manage fiscal configuration",
        [PermissionCodes.IntegrationsApiKeysManage] = "Manage API keys",
        [PermissionCodes.IntegrationsWebhooksManage] = "Manage webhooks",
        [PermissionCodes.PluginsManage] = "Manage plugins",
        [PermissionCodes.SyncConflictsResolve] = "Resolve synchronization conflicts",
        [PermissionCodes.AuditRead] = "Read the audit trail",
        [PermissionCodes.AuditExport] = "Export the audit trail",
        [PermissionCodes.SystemBackupsManage] = "Manage backups and restores",
        [PermissionCodes.SystemKeysManage] = "Manage encryption keys",
        [PermissionCodes.SystemDataExportAll] = "Export all data",
    };

    /// <summary>Gets every permission of the catalog with its module, description and sensitivity.</summary>
    public static IReadOnlyList<PermissionDefinition> All { get; } =
        PermissionCodes.All.Select(code => new PermissionDefinition(code, ModuleOf(code), Descriptions[code], PermissionCodes.IsSensitive(code))).ToList();

    /// <summary>Resolves the module a permission belongs to from its code prefix.</summary>
    /// <param name="code">The permission code, for example <c>roles.manage</c>.</param>
    /// <returns>The module name, for example <c>users</c>.</returns>
    public static string ModuleOf(string code)
    {
        var prefix = code[..code.IndexOf('.', StringComparison.Ordinal)];

        return prefix switch
        {
            "roles" => "users",
            "pos" => "catalog",
            "integrations" or "plugins" or "sync" => "integrations",
            "audit" or "system" => "system",
            _ => prefix,
        };
    }
}
