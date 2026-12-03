// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Sales.Domain;

/// <summary>
/// State of a sale (spec section 4). Reachable: DRAFT, PARKED (POS-02), SPLIT (POS-05), COMPLETED, DISCARDED, VOIDED and VOID_PENDING_FISCAL
/// (reserved for the fiscal plugin of Fase 3). PARTIALLY_PAID is declared for Fase 3 and no transition leads to it.
/// </summary>
public enum SaleStatus
{
    /// <summary>The draft value.</summary>
    Draft,
    /// <summary>The parked value.</summary>
    Parked,
    /// <summary>The split value.</summary>
    Split,
    /// <summary>The partially paid value.</summary>
    PartiallyPaid,
    /// <summary>The completed value.</summary>
    Completed,
    /// <summary>The discarded value.</summary>
    Discarded,
    /// <summary>The voided value.</summary>
    Voided,
    /// <summary>The void pending fiscal value.</summary>
    VoidPendingFiscal,
}

/// <summary>Who may edit a sale and which transitions exist: the state table of the spec, in one place.</summary>
public static class SaleStatusRules
{
    /// <summary>Only DRAFT sales accept edits (SALE_NOT_EDITABLE otherwise).</summary>
    public static bool IsEditable(SaleStatus status) => status == SaleStatus.Draft;

    /// <summary>The states the purge job of POS-01 RN-7 / POS-02 RN-5 discards when they have no activity for 24 hours.</summary>
    public static bool IsPurgeable(SaleStatus status) => status is SaleStatus.Draft or SaleStatus.Parked;

    /// <summary>The states that block the closing of a cash session (CAJ-02 RN-3).</summary>
    public static bool BlocksSessionClosing(SaleStatus status) => status is SaleStatus.Draft or SaleStatus.Parked;

    /// <summary>Can transition.</summary>
    /// <param name="from">The from.</param>
    /// <param name="to">The to.</param>
    /// <returns>The result.</returns>
    public static bool CanTransition(SaleStatus from, SaleStatus to) => (from, to) switch
    {
        (SaleStatus.Draft, SaleStatus.Completed) => true,
        (SaleStatus.Draft, SaleStatus.Discarded) => true,
        (SaleStatus.Draft, SaleStatus.Parked) => true,
        (SaleStatus.Draft, SaleStatus.Split) => true,
        (SaleStatus.Parked, SaleStatus.Draft) => true,
        (SaleStatus.Parked, SaleStatus.Discarded) => true,
        (SaleStatus.Completed, SaleStatus.Voided) => true,
        (SaleStatus.Completed, SaleStatus.VoidPendingFiscal) => true,
        (SaleStatus.VoidPendingFiscal, SaleStatus.Voided) => true,
        _ => false,
    };
}
