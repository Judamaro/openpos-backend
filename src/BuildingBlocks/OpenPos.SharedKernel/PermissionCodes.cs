// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel;

/// <summary>Permission codes of spec Annex A (<c>module.resource.action</c>). Sensitive permissions (marked with a star in the spec) allow supervisor override and are always audited.</summary>
public static class PermissionCodes
{
    public const string SettingsBusinessRead = "settings.business.read";
    public const string SettingsBusinessUpdate = "settings.business.update";
    public const string SettingsTaxesManage = "settings.taxes.manage";
    public const string SettingsBranchesManage = "settings.branches.manage";
    public const string SettingsPaymentsManage = "settings.payments.manage";
    public const string SettingsPrintingManage = "settings.printing.manage";
    public const string SettingsSecurityManage = "settings.security.manage";
    public const string UsersRead = "users.read";
    public const string UsersCreate = "users.create";
    public const string UsersUpdate = "users.update";
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string CatalogRead = "catalog.read";
    public const string CatalogCategoriesManage = "catalog.categories.manage";
    public const string CatalogProductsCreate = "catalog.products.create";
    public const string CatalogProductsUpdate = "catalog.products.update";
    public const string CatalogPricesUpdate = "catalog.prices.update";
    public const string CatalogImport = "catalog.import";
    public const string CatalogExport = "catalog.export";
    public const string PosCatalogRead = "pos.catalog.read";
    public const string InventoryRead = "inventory.read";
    public const string InventoryAdjust = "inventory.adjust";
    public const string InventoryAdjustApprove = "inventory.adjust.approve";
    public const string InventorySettingsUpdate = "inventory.settings.update";
    public const string InventoryCountApprove = "inventory.count.approve";
    public const string InventoryTransferDispatch = "inventory.transfer.dispatch";
    public const string InventoryTransferReceive = "inventory.transfer.receive";
    public const string SalesCreate = "sales.create";
    public const string SalesPriceOverride = "sales.price.override";
    public const string SalesDiscountApply = "sales.discount.apply";
    public const string SalesDiscountApplyAboveLimit = "sales.discount.apply_above_limit";
    public const string SalesLineRemoveAfterPrint = "sales.line.remove_after_print";
    public const string SalesVoid = "sales.void";
    public const string SalesVoidClosedSession = "sales.void.closed_session";
    public const string SalesReceiptReprint = "sales.receipt.reprint";
    public const string CashSessionOpen = "cash.session.open";
    public const string CashSessionClose = "cash.session.close";
    public const string CashSessionUseShared = "cash.session.use_shared";
    public const string CashSessionReadOwn = "cash.session.read_own";
    public const string CashMovementCreate = "cash.movement.create";
    public const string CashMovementApprove = "cash.movement.approve";
    public const string CashDifferenceApprove = "cash.difference.approve";
    public const string CustomersRead = "customers.read";
    public const string CustomersCreate = "customers.create";
    public const string CustomersUpdate = "customers.update";
    public const string CustomersDelete = "customers.delete";
    public const string CustomersHistoryRead = "customers.history.read";
    public const string CustomersCreditManage = "customers.credit.manage";
    public const string PurchasingSuppliersRead = "purchasing.suppliers.read";
    public const string PurchasingSuppliersManage = "purchasing.suppliers.manage";
    public const string PurchasingOrdersApprove = "purchasing.orders.approve";
    public const string PurchasingReceiptsCreate = "purchasing.receipts.create";
    public const string PurchasingReceiptsPost = "purchasing.receipts.post";
    public const string PurchasingReceiptsOverReceive = "purchasing.receipts.over_receive";
    public const string PurchasingReceiptsDirect = "purchasing.receipts.direct";
    public const string ReportsSalesRead = "reports.sales.read";
    public const string ReportsCashRead = "reports.cash.read";
    public const string ReportsDashboardRead = "reports.dashboard.read";
    public const string ReportsMarginRead = "reports.margin.read";
    public const string ReportsInventoryRead = "reports.inventory.read";
    public const string ReportsExport = "reports.export";
    public const string MarketingCouponsManage = "marketing.coupons.manage";
    public const string FiscalRead = "fiscal.read";
    public const string FiscalManage = "fiscal.manage";
    public const string IntegrationsApiKeysManage = "integrations.api_keys.manage";
    public const string IntegrationsWebhooksManage = "integrations.webhooks.manage";
    public const string PluginsManage = "plugins.manage";
    public const string SyncConflictsResolve = "sync.conflicts.resolve";
    public const string AuditRead = "audit.read";
    public const string AuditExport = "audit.export";
    public const string SystemBackupsManage = "system.backups.manage";
    public const string SystemKeysManage = "system.keys.manage";
    public const string SystemDataExportAll = "system.data.export_all";

    /// <summary>Every permission code of the catalog.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        SettingsBusinessRead,
        SettingsBusinessUpdate,
        SettingsTaxesManage,
        SettingsBranchesManage,
        SettingsPaymentsManage,
        SettingsPrintingManage,
        SettingsSecurityManage,
        UsersRead,
        UsersCreate,
        UsersUpdate,
        RolesRead,
        RolesManage,
        CatalogRead,
        CatalogCategoriesManage,
        CatalogProductsCreate,
        CatalogProductsUpdate,
        CatalogPricesUpdate,
        CatalogImport,
        CatalogExport,
        PosCatalogRead,
        InventoryRead,
        InventoryAdjust,
        InventoryAdjustApprove,
        InventorySettingsUpdate,
        InventoryCountApprove,
        InventoryTransferDispatch,
        InventoryTransferReceive,
        SalesCreate,
        SalesPriceOverride,
        SalesDiscountApply,
        SalesDiscountApplyAboveLimit,
        SalesLineRemoveAfterPrint,
        SalesVoid,
        SalesVoidClosedSession,
        SalesReceiptReprint,
        CashSessionOpen,
        CashSessionClose,
        CashSessionUseShared,
        CashSessionReadOwn,
        CashMovementCreate,
        CashMovementApprove,
        CashDifferenceApprove,
        CustomersRead,
        CustomersCreate,
        CustomersUpdate,
        CustomersDelete,
        CustomersHistoryRead,
        CustomersCreditManage,
        PurchasingSuppliersRead,
        PurchasingSuppliersManage,
        PurchasingOrdersApprove,
        PurchasingReceiptsCreate,
        PurchasingReceiptsPost,
        PurchasingReceiptsOverReceive,
        PurchasingReceiptsDirect,
        ReportsSalesRead,
        ReportsCashRead,
        ReportsDashboardRead,
        ReportsMarginRead,
        ReportsInventoryRead,
        ReportsExport,
        MarketingCouponsManage,
        FiscalRead,
        FiscalManage,
        IntegrationsApiKeysManage,
        IntegrationsWebhooksManage,
        PluginsManage,
        SyncConflictsResolve,
        AuditRead,
        AuditExport,
        SystemBackupsManage,
        SystemKeysManage,
        SystemDataExportAll,
    ];

    /// <summary>Sensitive permissions (star in Annex A).</summary>
    public static IReadOnlySet<string> Sensitive { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        CatalogPricesUpdate,
        InventoryAdjust,
        InventoryAdjustApprove,
        InventoryCountApprove,
        SalesPriceOverride,
        SalesDiscountApplyAboveLimit,
        SalesLineRemoveAfterPrint,
        SalesVoid,
        SalesVoidClosedSession,
        CashMovementApprove,
        CashDifferenceApprove,
        CustomersDelete,
        CustomersCreditManage,
        PurchasingReceiptsOverReceive,
        ReportsMarginRead,
        ReportsExport,
        IntegrationsApiKeysManage,
        PluginsManage,
        AuditExport,
        SystemBackupsManage,
        SystemKeysManage,
        SystemDataExportAll,
    };

    public static bool IsSensitive(string permission) => Sensitive.Contains(permission);
}
