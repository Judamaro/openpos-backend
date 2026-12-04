// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>Builds the neutral receipt of a COMPLETED or VOIDED sale from its stored snapshots and the legal data of the business.</summary>
/// <param name="settings">The business settings.</param>
/// <param name="users">The users (cashier names).</param>
/// <param name="branches">The branches and registers.</param>
/// <param name="customers">The customers.</param>
/// <param name="customerCredit">The credit ledger of the customers (the pending balance of a STORE_CREDIT sale).</param>
/// <param name="customerLoyalty">The loyalty ledger of the customers (the points a sale earned).</param>
internal sealed class ReceiptBuilder(
    IBusinessSettingsReader settings,
    IUserDirectory users,
    IBranchDirectory branches,
    ICustomerDirectory customers,
    ICustomerCreditLedger customerCredit,
    ICustomerLoyaltyLedger customerLoyalty)
{
    /// <summary>The legend of a voided sale (POS-06 RN-6, TIC-03 RN-2).</summary>
    public const string VoidedLegend = "ANULADA";

    /// <summary>Builds the receipt.</summary>
    /// <param name="sale">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The receipt, or an error when the sale has none.</returns>
    public async Task<Result<ReceiptDocument>> BuildAsync(Sale sale, CancellationToken cancellationToken)
    {
        var layaway = sale.Status == SaleStatus.PartiallyPaid;
        if (!layaway && (sale.Status is not (SaleStatus.Completed or SaleStatus.Voided) || sale.TicketNumber is null))
        {
            return SaleErrors.NoReceipt(sale.Status);
        }

        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return SaleErrors.SetupRequired();
        }

        var cashier = await users.GetAsync(sale.CashierId, cancellationToken);
        var register = await branches.GetRegisterAsync(sale.RegisterId, cancellationToken);
        var branch = await branches.GetAsync(sale.BranchId, cancellationToken);
        var customer = await customers.GetAsync(sale.CustomerId, cancellationToken);
        var voided = sale.Status == SaleStatus.Voided;
        var creditBalance = sale.Payments.Any(payment => payment.Kind == PaymentKind.StoreCredit)
            ? await customerCredit.GetBalanceAfterSaleChargeAsync(sale.Id, cancellationToken)
            : null;

        var earned = sale.Status == SaleStatus.Completed && sale.CustomerId != CustomerIds.ConsumidorFinal
            ? await customerLoyalty.GetEarnedBySaleAsync(sale.Id, cancellationToken)
            : null;

        return new ReceiptDocument(
            sale.Id,
            sale.TicketNumber,
            voided ? "VOIDED" : layaway ? "PARTIALLY_PAID" : "COMPLETED",
            voided,
            voided ? VoidedLegend : null,
            false,
            null,
            null,
            new ReceiptBusiness(business.LegalName, business.TradeName, business.TaxId, business.Address, business.City, business.LogoMonoAssetId),
            branch?.Name,
            register?.Name,
            cashier?.FullName,
            customer is null or { IsSystem: true } ? null : new ReceiptCustomer(customer.Id, customer.DisplayName, customer.DocumentType, customer.DocumentNumber),
            sale.CompletedAt ?? sale.LastActivityAt,
            business.Timezone,
            business.Locale,
            sale.Currency,
            business.CurrencySymbol,
            sale.MinorUnits,
            [.. sale.Lines.OrderBy(line => line.LineNo).Select(line => new ReceiptLine(line.Sku, line.Name, line.Quantity, line.Uom, line.UnitPrice, line.DiscountAmount + line.DocumentDiscountShare, line.TaxAmount, line.Total, line.Note, line.IsModifier))],
            sale.Subtotal,
            sale.DiscountTotal,
            [.. sale.TaxBreakdown.Select(entry => new ReceiptTax(entry.Name, entry.Rate, entry.TaxableBase, entry.TaxAmount, entry.Type == TaxRateType.FixedPerUnit))],
            sale.TaxTotal,
            sale.Total,
            sale.RoundingAdjustment,
            [.. sale.Payments.OrderBy(payment => payment.Position).Select(payment => new ReceiptPayment(payment.MethodName, KindName(payment.Kind), payment.Amount, payment.TenderedAmount, payment.ChangeAmount, payment.Reference, payment.CardBrand?.ToString().ToUpperInvariant(), payment.Last4))],
            sale.PaidTotal,
            sale.ChangeTotal,
            sale.Payments.Any(payment => payment.OpensDrawer),
            QrContentFor(sale.Id),
            CreditBalance: creditBalance,
            Layaway: layaway && sale.LayawayExpiresAt is { } expiresAt ? new ReceiptLayaway(sale.Total, sale.PaidTotal, sale.LayawayBalance, expiresAt) : null,
            Loyalty: earned is null ? null : new ReceiptLoyalty(earned.Points, earned.BalanceAfter));
    }

    /// <summary>The content of the QR code: the public receipt URL (TIC-02 is Fase 2, the path is reserved).</summary>
    /// <param name="saleId">The sale.</param>
    /// <returns>The path.</returns>
    public static string QrContentFor(Guid saleId) => $"/r/{saleId}";

    /// <summary>The upper snake name of a payment kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string KindName(PaymentKind kind) =>
        kind switch
        {
            PaymentKind.StoreCredit => "STORE_CREDIT",
            _ => kind.ToString().ToUpperInvariant(),
        };
}
