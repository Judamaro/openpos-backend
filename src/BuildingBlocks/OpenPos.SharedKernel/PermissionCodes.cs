// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel;

/// <summary>Permission codes of spec Annex A (<c>module.resource.action</c>). Sensitive permissions (marked with a star in the spec) allow supervisor override and are always audited.</summary>
public static class PermissionCodes
{
    /// <summary>Permission <c>settings.business.read</c> of the Annex A catalog.</summary>
    public const string SettingsBusinessRead = "settings.business.read";

    /// <summary>Permission <c>settings.business.update</c> of the Annex A catalog.</summary>
    public const string SettingsBusinessUpdate = "settings.business.update";

    /// <summary>Permission <c>settings.taxes.manage</c> of the Annex A catalog.</summary>
    public const string SettingsTaxesManage = "settings.taxes.manage";

    /// <summary>Permission <c>settings.branches.manage</c> of the Annex A catalog.</summary>
    public const string SettingsBranchesManage = "settings.branches.manage";

    /// <summary>Permission <c>settings.payments.manage</c> of the Annex A catalog.</summary>
    public const string SettingsPaymentsManage = "settings.payments.manage";

    /// <summary>Permission <c>settings.printing.manage</c> of the Annex A catalog.</summary>
    public const string SettingsPrintingManage = "settings.printing.manage";

    /// <summary>Permission <c>settings.security.manage</c> of the Annex A catalog.</summary>
    public const string SettingsSecurityManage = "settings.security.manage";

    /// <summary>Permission <c>users.read</c> of the Annex A catalog.</summary>
    public const string UsersRead = "users.read";

    /// <summary>Permission <c>users.create</c> of the Annex A catalog.</summary>
    public const string UsersCreate = "users.create";

    /// <summary>Permission <c>users.update</c> of the Annex A catalog.</summary>
    public const string UsersUpdate = "users.update";

    /// <summary>Permission <c>roles.read</c> of the Annex A catalog.</summary>
    public const string RolesRead = "roles.read";

    /// <summary>Permission <c>roles.manage</c> of the Annex A catalog.</summary>
    public const string RolesManage = "roles.manage";

    /// <summary>Permission <c>catalog.read</c> of the Annex A catalog.</summary>
    public const string CatalogRead = "catalog.read";

    /// <summary>Permission <c>catalog.categories.manage</c> of the Annex A catalog.</summary>
    public const string CatalogCategoriesManage = "catalog.categories.manage";

    /// <summary>Permission <c>catalog.products.create</c> of the Annex A catalog.</summary>
    public const string CatalogProductsCreate = "catalog.products.create";

    /// <summary>Permission <c>catalog.products.update</c> of the Annex A catalog.</summary>
    public const string CatalogProductsUpdate = "catalog.products.update";

    /// <summary>Permission <c>catalog.prices.update</c> of the Annex A catalog.</summary>
    public const string CatalogPricesUpdate = "catalog.prices.update";

    /// <summary>Permission <c>catalog.import</c> of the Annex A catalog.</summary>
    public const string CatalogImport = "catalog.import";

    /// <summary>Permission <c>catalog.export</c> of the Annex A catalog.</summary>
    public const string CatalogExport = "catalog.export";

    /// <summary>Permission <c>pos.catalog.read</c> of the Annex A catalog.</summary>
    public const string PosCatalogRead = "pos.catalog.read";

    /// <summary>Permission <c>inventory.read</c> of the Annex A catalog.</summary>
    public const string InventoryRead = "inventory.read";

    /// <summary>Permission <c>inventory.adjust</c> of the Annex A catalog.</summary>
    public const string InventoryAdjust = "inventory.adjust";

    /// <summary>Permission <c>inventory.adjust.approve</c> of the Annex A catalog.</summary>
    public const string InventoryAdjustApprove = "inventory.adjust.approve";

    /// <summary>Permission <c>inventory.settings.update</c> of the Annex A catalog.</summary>
    public const string InventorySettingsUpdate = "inventory.settings.update";

    /// <summary>Permission <c>inventory.count.approve</c> of the Annex A catalog.</summary>
    public const string InventoryCountApprove = "inventory.count.approve";

    /// <summary>Permission <c>inventory.transfer.dispatch</c> of the Annex A catalog.</summary>
    public const string InventoryTransferDispatch = "inventory.transfer.dispatch";

    /// <summary>Permission <c>inventory.transfer.receive</c> of the Annex A catalog.</summary>
    public const string InventoryTransferReceive = "inventory.transfer.receive";

    /// <summary>Permission <c>sales.create</c> of the Annex A catalog.</summary>
    public const string SalesCreate = "sales.create";

    /// <summary>Permission <c>sales.price.override</c> of the Annex A catalog.</summary>
    public const string SalesPriceOverride = "sales.price.override";

    /// <summary>Permission <c>sales.discount.apply</c> of the Annex A catalog.</summary>
    public const string SalesDiscountApply = "sales.discount.apply";

    /// <summary>Permission <c>sales.discount.apply_above_limit</c> of the Annex A catalog.</summary>
    public const string SalesDiscountApplyAboveLimit = "sales.discount.apply_above_limit";

    /// <summary>Permission <c>sales.line.remove_after_print</c> of the Annex A catalog.</summary>
    public const string SalesLineRemoveAfterPrint = "sales.line.remove_after_print";

    /// <summary>Permission <c>sales.void</c> of the Annex A catalog.</summary>
    public const string SalesVoid = "sales.void";

    /// <summary>Permission <c>sales.void.closed_session</c> of the Annex A catalog.</summary>
    public const string SalesVoidClosedSession = "sales.void.closed_session";

    /// <summary>Permission <c>sales.layaway.cancel</c> (cancel a layaway and give back what was paid; sensitive, added by phase 2).</summary>
    public const string SalesLayawayCancel = "sales.layaway.cancel";

    /// <summary>Permission <c>sales.receipt.reprint</c> of the Annex A catalog.</summary>
    public const string SalesReceiptReprint = "sales.receipt.reprint";

    /// <summary>Permission <c>cash.session.open</c> of the Annex A catalog.</summary>
    public const string CashSessionOpen = "cash.session.open";

    /// <summary>Permission <c>cash.session.close</c> of the Annex A catalog.</summary>
    public const string CashSessionClose = "cash.session.close";

    /// <summary>Permission <c>cash.session.use_shared</c> of the Annex A catalog.</summary>
    public const string CashSessionUseShared = "cash.session.use_shared";

    /// <summary>Permission <c>cash.session.read_own</c> of the Annex A catalog.</summary>
    public const string CashSessionReadOwn = "cash.session.read_own";

    /// <summary>Permission <c>cash.session.release</c> (free an open session from its cashier without closing it, so another cashier can take it; sensitive).</summary>
    public const string CashSessionRelease = "cash.session.release";

    /// <summary>Permission <c>cash.movement.create</c> of the Annex A catalog.</summary>
    public const string CashMovementCreate = "cash.movement.create";

    /// <summary>Permission <c>cash.movement.approve</c> of the Annex A catalog.</summary>
    public const string CashMovementApprove = "cash.movement.approve";

    /// <summary>Permission <c>cash.difference.approve</c> of the Annex A catalog.</summary>
    public const string CashDifferenceApprove = "cash.difference.approve";

    /// <summary>Permission <c>customers.read</c> of the Annex A catalog.</summary>
    public const string CustomersRead = "customers.read";

    /// <summary>Permission <c>customers.create</c> of the Annex A catalog.</summary>
    public const string CustomersCreate = "customers.create";

    /// <summary>Permission <c>customers.update</c> of the Annex A catalog.</summary>
    public const string CustomersUpdate = "customers.update";

    /// <summary>Permission <c>customers.delete</c> of the Annex A catalog.</summary>
    public const string CustomersDelete = "customers.delete";

    /// <summary>Permission <c>customers.history.read</c> of the Annex A catalog.</summary>
    public const string CustomersHistoryRead = "customers.history.read";

    /// <summary>Permission <c>customers.credit.manage</c> of the Annex A catalog.</summary>
    public const string CustomersCreditManage = "customers.credit.manage";

    /// <summary>Permission <c>customers.credit.payment</c> (record a payment on a customer credit account; not sensitive, added by phase 2).</summary>
    public const string CustomersCreditPayment = "customers.credit.payment";

    /// <summary>Permission <c>purchasing.suppliers.read</c> of the Annex A catalog.</summary>
    public const string PurchasingSuppliersRead = "purchasing.suppliers.read";

    /// <summary>Permission <c>purchasing.suppliers.manage</c> of the Annex A catalog.</summary>
    public const string PurchasingSuppliersManage = "purchasing.suppliers.manage";

    /// <summary>Permission <c>purchasing.orders.manage</c> (create, edit, cancel and close purchase orders; not sensitive, added by phase 2).</summary>
    public const string PurchasingOrdersManage = "purchasing.orders.manage";

    /// <summary>Permission <c>purchasing.orders.approve</c> of the Annex A catalog.</summary>
    public const string PurchasingOrdersApprove = "purchasing.orders.approve";

    /// <summary>Permission <c>purchasing.receipts.create</c> of the Annex A catalog.</summary>
    public const string PurchasingReceiptsCreate = "purchasing.receipts.create";

    /// <summary>Permission <c>purchasing.receipts.post</c> of the Annex A catalog.</summary>
    public const string PurchasingReceiptsPost = "purchasing.receipts.post";

    /// <summary>Permission <c>purchasing.receipts.over_receive</c> of the Annex A catalog.</summary>
    public const string PurchasingReceiptsOverReceive = "purchasing.receipts.over_receive";

    /// <summary>Permission <c>purchasing.receipts.direct</c> of the Annex A catalog.</summary>
    public const string PurchasingReceiptsDirect = "purchasing.receipts.direct";

    /// <summary>Permission <c>reports.sales.read</c> of the Annex A catalog.</summary>
    public const string ReportsSalesRead = "reports.sales.read";

    /// <summary>Permission <c>reports.cash.read</c> of the Annex A catalog.</summary>
    public const string ReportsCashRead = "reports.cash.read";

    /// <summary>Permission <c>reports.dashboard.read</c> of the Annex A catalog.</summary>
    public const string ReportsDashboardRead = "reports.dashboard.read";

    /// <summary>Permission <c>reports.margin.read</c> of the Annex A catalog.</summary>
    public const string ReportsMarginRead = "reports.margin.read";

    /// <summary>Permission <c>reports.inventory.read</c> of the Annex A catalog.</summary>
    public const string ReportsInventoryRead = "reports.inventory.read";

    /// <summary>Permission <c>reports.export</c> of the Annex A catalog.</summary>
    public const string ReportsExport = "reports.export";

    /// <summary>Permission <c>marketing.coupons.manage</c> of the Annex A catalog.</summary>
    public const string MarketingCouponsManage = "marketing.coupons.manage";

    /// <summary>Permission <c>fiscal.read</c> of the Annex A catalog.</summary>
    public const string FiscalRead = "fiscal.read";

    /// <summary>Permission <c>fiscal.manage</c> of the Annex A catalog.</summary>
    public const string FiscalManage = "fiscal.manage";

    /// <summary>Permission <c>integrations.api_keys.manage</c> of the Annex A catalog.</summary>
    public const string IntegrationsApiKeysManage = "integrations.api_keys.manage";

    /// <summary>Permission <c>integrations.webhooks.manage</c> of the Annex A catalog.</summary>
    public const string IntegrationsWebhooksManage = "integrations.webhooks.manage";

    /// <summary>Permission <c>plugins.manage</c> of the Annex A catalog.</summary>
    public const string PluginsManage = "plugins.manage";

    /// <summary>Permission <c>sync.conflicts.resolve</c> of the Annex A catalog.</summary>
    public const string SyncConflictsResolve = "sync.conflicts.resolve";

    /// <summary>Permission <c>audit.read</c> of the Annex A catalog.</summary>
    public const string AuditRead = "audit.read";

    /// <summary>Permission <c>audit.export</c> of the Annex A catalog.</summary>
    public const string AuditExport = "audit.export";

    /// <summary>Permission <c>system.backups.manage</c> of the Annex A catalog.</summary>
    public const string SystemBackupsManage = "system.backups.manage";

    /// <summary>Permission <c>system.keys.manage</c> of the Annex A catalog.</summary>
    public const string SystemKeysManage = "system.keys.manage";

    /// <summary>Permission <c>system.data.export_all</c> of the Annex A catalog.</summary>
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
        SalesLayawayCancel,
        SalesReceiptReprint,
        CashSessionOpen,
        CashSessionClose,
        CashSessionUseShared,
        CashSessionReadOwn,
        CashSessionRelease,
        CashMovementCreate,
        CashMovementApprove,
        CashDifferenceApprove,
        CustomersRead,
        CustomersCreate,
        CustomersUpdate,
        CustomersDelete,
        CustomersHistoryRead,
        CustomersCreditManage,
        CustomersCreditPayment,
        PurchasingSuppliersRead,
        PurchasingSuppliersManage,
        PurchasingOrdersManage,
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
        SalesLayawayCancel,
        CashSessionRelease,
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

    /// <summary>Returns true when the permission is sensitive (star in Annex A).</summary>
    /// <param name="permission">Permission code to check.</param>
    /// <returns>True when the permission allows supervisor override and is always audited.</returns>
    public static bool IsSensitive(string permission) => Sensitive.Contains(permission);
}
