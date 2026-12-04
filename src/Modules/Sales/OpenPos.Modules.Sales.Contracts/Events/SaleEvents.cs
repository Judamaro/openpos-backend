// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>A DRAFT was discarded by the cashier (<c>reason = MANUAL</c>) or by the purge job after 24 h of inactivity (<c>EXPIRED</c>).</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="BranchId">The branch identifier.</param>
/// <param name="RegisterId">The register identifier.</param>
/// <param name="CashSessionId">The cash session identifier.</param>
/// <param name="CashierId">The cashier identifier.</param>
/// <param name="LineCount">The line count.</param>
/// <param name="Total">The total.</param>
/// <param name="Reason">The reason.</param>
[IntegrationEventType("sale.discarded")]
public sealed record SaleDiscarded(
    Guid SaleId,
    Guid BranchId,
    Guid RegisterId,
    Guid CashSessionId,
    Guid CashierId,
    int LineCount,
    [property: MoneyString] decimal Total,
    string Reason) : IIntegrationEvent;

/// <summary>A discount above the role limit was applied with a supervisor override (POS-03). <c>LineId</c> is null for a document discount.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="BranchId">The branch identifier.</param>
/// <param name="LineId">The line identifier.</param>
/// <param name="Scope">The scope.</param>
/// <param name="DiscountType">The discount type.</param>
/// <param name="DiscountValue">The discount value.</param>
/// <param name="ReasonCode">The reason code.</param>
/// <param name="EffectivePercent">The effective percent.</param>
/// <param name="LimitPercent">The limit percent.</param>
/// <param name="ActorId">The actor identifier.</param>
/// <param name="AuthorizedBy">The authorized by.</param>
/// <param name="ViaOverrideToken">The via override token.</param>
[IntegrationEventType("sale.discount_applied")]
public sealed record SaleDiscountApplied(
    Guid SaleId,
    Guid BranchId,
    Guid? LineId,
    string Scope,
    string DiscountType,
    [property: MoneyString] decimal DiscountValue,
    string? ReasonCode,
    [property: RateString] decimal EffectivePercent,
    [property: RateString] decimal LimitPercent,
    Guid ActorId,
    Guid AuthorizedBy,
    bool ViaOverrideToken) : IIntegrationEvent;

/// <summary>A DRAFT sale was split into several child DRAFT sales that are charged separately (POS-05). The parent is terminal and never reaches reports.</summary>
/// <param name="SaleId">The original sale (now SPLIT).</param>
/// <param name="BranchId">The branch identifier.</param>
/// <param name="RegisterId">The register identifier.</param>
/// <param name="CashSessionId">The cash session identifier.</param>
/// <param name="CashierId">The cashier that split the sale.</param>
/// <param name="ChildSaleIds">The child sales, in the order of the parts.</param>
[IntegrationEventType("sale.split")]
public sealed record SaleSplit(
    Guid SaleId,
    Guid BranchId,
    Guid RegisterId,
    Guid CashSessionId,
    Guid CashierId,
    IReadOnlyList<Guid> ChildSaleIds) : IIntegrationEvent;
