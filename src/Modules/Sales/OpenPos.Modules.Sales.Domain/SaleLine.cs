// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>What the catalog says about a variant when it is added to a cart (all of it is copied into the line).</summary>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="Sku">The sku.</param>
/// <param name="Name">The name.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="PriceOverridden">The price overridden.</param>
/// <param name="SellBy">The sell by.</param>
/// <param name="Uom">The uom.</param>
/// <param name="NoDiscount">The no discount.</param>
/// <param name="TaxProfile">The tax profile.</param>
public sealed record LineSpec(
    Guid VariantId,
    string Sku,
    string Name,
    decimal UnitPrice,
    bool PriceOverridden,
    SellBy SellBy,
    string? Uom,
    bool NoDiscount,
    TaxProfileSnapshot TaxProfile);

/// <summary>A modifier the cashier picked for a line, resolved against the catalog (CAT-05).</summary>
/// <param name="OptionId">The option of the catalog.</param>
/// <param name="Name">The name of the option, copied to the sub-line.</param>
/// <param name="PriceDelta">The amount added per unit of the parent line.</param>
public sealed record ModifierSpec(Guid OptionId, string Name, decimal PriceDelta);

/// <summary>A line of a sale with the snapshots of what was sold (sku, name, price, tax profile) and the amounts the engine computed.</summary>
public sealed class SaleLine : VersionedEntity<Guid>
{
    private readonly List<SaleLineTax> _taxes = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private SaleLine()
    {
    }

    /// <summary>Gets the sale identifier.</summary>
    public Guid SaleId { get; private set; }

    /// <summary>Gets the line no.</summary>
    public int LineNo { get; private set; }

    /// <summary>Gets the line a modifier sub-line belongs to, or null for a regular line (CAT-05).</summary>
    public Guid? ParentLineId { get; private set; }

    /// <summary>Gets a value indicating whether the line is a modifier sub-line: it follows its parent and cannot be edited on its own.</summary>
    public bool IsModifier { get; private set; }

    /// <summary>Gets the catalog option a modifier sub-line was created from, or null.</summary>
    public Guid? ModifierOptionId { get; private set; }

    /// <summary>Gets the variant identifier.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the sku.</summary>
    public string Sku { get; private set; } = string.Empty;

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the sell by.</summary>
    public SellBy SellBy { get; private set; }

    /// <summary>Gets the uom.</summary>
    public string? Uom { get; private set; }

    /// <summary>Snapshot of <c>no_discount</c>: such a line takes no line discount and no share of the document discount (POS-03 RN-6).</summary>
    public bool NoDiscount { get; private set; }

    /// <summary>Gets the quantity.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Gets the unit price.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>Gets the unit price overridden.</summary>
    public bool UnitPriceOverridden { get; private set; }

    /// <summary>Average cost at the time of the sale (filled when the sale completes: INV-02).</summary>
    public decimal? UnitCostSnapshot { get; private set; }

    /// <summary>Gets the discount type.</summary>
    public DiscountKind? DiscountType { get; private set; }

    /// <summary>Gets the discount value.</summary>
    public decimal? DiscountValue { get; private set; }

    /// <summary>Gets the discount reason code.</summary>
    public string? DiscountReasonCode { get; private set; }

    /// <summary>Gets the discount authorized by.</summary>
    public Guid? DiscountAuthorizedBy { get; private set; }

    /// <summary>Gets the note.</summary>
    public string? Note { get; private set; }

    // ----- computed by the engine ---------------------------------------------------------------------------------------------

    /// <summary>Gets the gross amount.</summary>
    public decimal GrossAmount { get; private set; }

    /// <summary>Gets the discount amount.</summary>
    public decimal DiscountAmount { get; private set; }

    /// <summary>Gets the document discount share.</summary>
    public decimal DocumentDiscountShare { get; private set; }

    /// <summary>Gets the net amount.</summary>
    public decimal NetAmount { get; private set; }

    /// <summary>Gets the tax amount.</summary>
    public decimal TaxAmount { get; private set; }

    /// <summary>Gets the total.</summary>
    public decimal Total { get; private set; }

    /// <summary>Gets the tax profile.</summary>
    public TaxProfileSnapshot TaxProfile { get; private set; } = TaxProfileSnapshot.None;

    /// <summary>Gets the taxes.</summary>
    public IReadOnlyList<SaleLineTax> Taxes => _taxes;

    /// <summary>Gets a value indicating whether has line discount.</summary>
    public bool HasLineDiscount => DiscountType is not null;

    /// <summary>The combined effective discount of the line, as a percentage of its gross (POS-03 RN-4).</summary>
    public decimal EffectiveDiscountPercent => DiscountLimits.EffectivePercent(GrossAmount, GrossAmount - DiscountAmount - DocumentDiscountShare);

    internal static SaleLine Create(Guid saleId, int lineNo, LineSpec spec, decimal quantity)
    {
        var line = new SaleLine
        {
            Id = Guid.CreateVersion7(),
            SaleId = saleId,
            LineNo = lineNo,
            VariantId = spec.VariantId,
            Sku = spec.Sku,
            Name = spec.Name,
            SellBy = spec.SellBy,
            Uom = spec.Uom,
            NoDiscount = spec.NoDiscount,
            Quantity = quantity,
            UnitPrice = spec.UnitPrice,
            UnitPriceOverridden = spec.PriceOverridden,
            TaxProfile = spec.TaxProfile,
        };
        return line;
    }

    /// <summary>A line of an offline sale: the snapshots and amounts the terminal charged, stored without recalculating.</summary>
    internal static SaleLine CreateOffline(Guid saleId, int lineNo, OfflineLineData data)
    {
        var line = new SaleLine
        {
            Id = data.Id,
            SaleId = saleId,
            LineNo = lineNo,
            VariantId = data.Spec.VariantId,
            Sku = data.Spec.Sku,
            Name = data.Spec.Name,
            SellBy = data.Spec.SellBy,
            Uom = data.Spec.Uom,
            NoDiscount = data.Spec.NoDiscount,
            Quantity = data.Quantity,
            UnitPrice = data.Spec.UnitPrice,
            UnitPriceOverridden = data.Spec.PriceOverridden,
            Note = data.Note,
            TaxProfile = data.Spec.TaxProfile,
        };
        if (data.Discount is not null)
        {
            line.SetDiscount(data.Discount, data.DiscountReasonCode, null);
        }

        line.ApplyPricing(data.Figures);
        return line;
    }

    /// <summary>The sub-line of a modifier of an offline sale, with the amounts the terminal charged.</summary>
    internal static SaleLine CreateOfflineModifier(Guid saleId, int lineNo, SaleLine parent, OfflineModifierData data, decimal quantity)
    {
        var line = CreateModifier(saleId, lineNo, parent, data.Modifier, quantity);
        if (data.Id is { } id)
        {
            line.Id = id;
        }

        line.ApplyPricing(data.Figures);
        return line;
    }

    /// <summary>
    /// The sub-line of a modifier: the quantity of the parent, the price delta as unit price, the variant, sku, unit, discountability and tax profile
    /// of the parent (reports and taxes work through the variant of the parent). It takes no line discount.
    /// </summary>
    internal static SaleLine CreateModifier(Guid saleId, int lineNo, SaleLine parent, ModifierSpec modifier, decimal quantity) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            SaleId = saleId,
            LineNo = lineNo,
            ParentLineId = parent.Id,
            IsModifier = true,
            ModifierOptionId = modifier.OptionId,
            VariantId = parent.VariantId,
            Sku = parent.Sku,
            Name = modifier.Name,
            SellBy = parent.SellBy,
            Uom = parent.Uom,
            NoDiscount = parent.NoDiscount,
            Quantity = quantity,
            UnitPrice = modifier.PriceDelta,
            TaxProfile = parent.TaxProfile,
        };

    /// <summary>The same sub-line under another parent, for the child sale of a split (the engine prices it afterwards).</summary>
    internal SaleLine CreateModifierPortion(Guid saleId, int lineNo, SaleLine parent, decimal quantity) =>
        CreateModifier(saleId, lineNo, parent, new ModifierSpec(ModifierOptionId ?? Guid.Empty, Name, UnitPrice), quantity);

    /// <summary>
    /// A portion of this line for a child sale of a split (POS-05 RN-4): same variant snapshot, price, override, note, tax profile and discount
    /// reason and authorizer; <paramref name="discount"/> is the (possibly prorated) line discount of the portion. The engine prices it afterwards.
    /// </summary>
    internal SaleLine CreatePortion(Guid saleId, int lineNo, decimal quantity, DiscountInput? discount)
    {
        var portion = new SaleLine
        {
            Id = Guid.CreateVersion7(),
            SaleId = saleId,
            LineNo = lineNo,
            VariantId = VariantId,
            Sku = Sku,
            Name = Name,
            SellBy = SellBy,
            Uom = Uom,
            NoDiscount = NoDiscount,
            Quantity = quantity,
            UnitPrice = UnitPrice,
            UnitPriceOverridden = UnitPriceOverridden,
            Note = Note,
            TaxProfile = TaxProfile,
        };
        if (discount is not null)
        {
            portion.SetDiscount(discount, DiscountReasonCode, DiscountAuthorizedBy);
        }

        return portion;
    }

    internal bool CanMergeWith(LineSpec spec) =>
        !IsModifier && VariantId == spec.VariantId && UnitPrice == spec.UnitPrice && UnitPriceOverridden == spec.PriceOverridden && !HasLineDiscount && Note is null;

    internal void SetQuantity(decimal quantity) => Quantity = quantity;

    internal void SetUnitPrice(decimal price)
    {
        UnitPrice = price;
        UnitPriceOverridden = true;
    }

    internal void SetNote(string? note) => Note = note;

    internal void SetDiscount(DiscountInput discount, string? reasonCode, Guid? authorizedBy)
    {
        DiscountType = discount.Kind;
        DiscountValue = discount.Value;
        DiscountReasonCode = reasonCode;
        DiscountAuthorizedBy = authorizedBy;
    }

    internal void ClearDiscount()
    {
        DiscountType = null;
        DiscountValue = null;
        DiscountReasonCode = null;
        DiscountAuthorizedBy = null;
    }

    internal void AuthorizeDiscount(Guid authorizedBy) => DiscountAuthorizedBy = authorizedBy;

    internal void SetTaxProfile(TaxProfileSnapshot profile) => TaxProfile = profile;

    internal void SetCostSnapshot(decimal cost) => UnitCostSnapshot = cost;

    internal void Renumber(int lineNo) => LineNo = lineNo;

    internal PricingLineInput ToPricingInput() => new(
        Id.ToString("N"),
        UnitPrice,
        Quantity,
        !NoDiscount,
        DiscountType is { } kind && DiscountValue is { } value ? new DiscountInput(kind, value) : null,
        TaxRulesForPricing);

    // A modifier that adds nothing (unit price 0) takes no taxes: a fixed-per-unit tax of the parent would otherwise be charged on "Sin cebolla".
    private IReadOnlyList<TaxRuleInput> TaxRulesForPricing => IsModifier && UnitPrice == 0m ? [] : TaxProfile.Rules;

    internal void ApplyPricing(PricedLine priced)
    {
        GrossAmount = priced.Gross;
        DiscountAmount = priced.LineDiscount;
        DocumentDiscountShare = priced.DocumentDiscountShare;
        NetAmount = priced.Net;
        TaxAmount = priced.TaxAmount;
        Total = priced.Total;

        var sameShape = _taxes.Count == priced.Taxes.Count;
        for (var i = 0; sameShape && i < _taxes.Count; i++)
        {
            sameShape = _taxes[i].Matches(i + 1, priced.Taxes[i].Rule);
        }

        if (sameShape)
        {
            for (var i = 0; i < _taxes.Count; i++)
            {
                _taxes[i].Apply(i + 1, priced.Taxes[i]);
            }

            return;
        }

        _taxes.Clear();
        for (var i = 0; i < priced.Taxes.Count; i++)
        {
            _taxes.Add(SaleLineTax.Create(Id, i + 1, priced.Taxes[i]));
        }
    }
}
