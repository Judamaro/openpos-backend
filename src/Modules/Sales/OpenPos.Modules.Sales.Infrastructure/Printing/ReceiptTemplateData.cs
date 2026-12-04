// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Builds the data a receipt template sees from the neutral document: text already formatted (money, quantities, local time), flags for the sections.</summary>
internal static class ReceiptTemplateData
{
    /// <summary>Builds the data.</summary>
    /// <param name="document">The receipt.</param>
    /// <returns>The data of the template.</returns>
    public static Dictionary<string, object?> Build(ReceiptDocument document)
    {
        string Money(decimal value) => MoneyFormatter.Money(value, document.MinorUnits, document.Locale);
        var local = LocalTime(document.IssuedAt, document.TimeZone);
        var business = document.Business;

        var data = new Dictionary<string, object?>
        {
            ["business"] = new Dictionary<string, object?>
            {
                ["legal_name"] = PrintMarkers.Clean(business.LegalName),
                ["trade_name"] = PrintMarkers.Clean(business.TradeName),
                ["has_trade_name"] = !string.IsNullOrWhiteSpace(business.TradeName) && business.TradeName != business.LegalName,
                ["tax_id"] = PrintMarkers.Clean(business.TaxId),
                ["address"] = PrintMarkers.Clean(business.Address),
                ["city"] = PrintMarkers.Clean(business.City),
                ["has_address"] = !string.IsNullOrWhiteSpace(business.Address),
            },
            ["ticket_number"] = PrintMarkers.Clean(document.TicketNumber),
            ["is_voided"] = document.IsVoided,
            ["void_legend"] = PrintMarkers.Clean(document.VoidLegend),
            ["is_copy"] = document.IsCopy,
            ["reprint_number"] = document.ReprintNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            ["reprinted_at"] = document.ReprintedAt is { } at ? LocalTime(at, document.TimeZone).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : string.Empty,
            ["issued_at"] = local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
            ["branch"] = PrintMarkers.Clean(document.BranchName),
            ["register"] = PrintMarkers.Clean(document.RegisterName),
            ["cashier"] = PrintMarkers.Clean(document.CashierName),
            ["has_customer"] = document.Customer is not null,
            ["customer"] = new Dictionary<string, object?>
            {
                ["name"] = PrintMarkers.Clean(document.Customer?.Name),
                ["document"] = PrintMarkers.Clean($"{document.Customer?.DocumentType} {document.Customer?.DocumentNumber}".Trim()),
            },
            ["symbol"] = PrintMarkers.Clean(document.CurrencySymbol),
            ["currency"] = document.Currency,
            ["lines"] = document.Lines.Select(line => (object?)new Dictionary<string, object?>
            {
                ["sku"] = PrintMarkers.Clean(line.Sku),
                ["name"] = PrintMarkers.Clean(line.Name),
                ["quantity"] = MoneyFormatter.Quantity(line.Quantity, document.Locale) + (string.IsNullOrWhiteSpace(line.Uom) ? string.Empty : " " + PrintMarkers.Clean(line.Uom)),
                ["unit_price"] = Money(line.UnitPrice),
                ["discount"] = Money(line.DiscountAmount),
                ["has_discount"] = line.DiscountAmount > 0,
                ["total"] = Money(line.Total),
                ["note"] = PrintMarkers.Clean(line.Note),
                ["has_note"] = !string.IsNullOrWhiteSpace(line.Note),
                ["is_modifier"] = line.IsModifier,
                ["has_amount"] = line.IsModifier && line.UnitPrice > 0,
            }).ToList(),
            ["subtotal"] = Money(document.Subtotal),
            ["discount_total"] = Money(document.DiscountTotal),
            ["has_discounts"] = document.DiscountTotal > 0,
            ["has_taxes"] = document.Taxes.Count > 0,
            ["taxes"] = document.Taxes.Select(tax => (object?)new Dictionary<string, object?>
            {
                ["name"] = PrintMarkers.Clean(tax.Name),
                ["rate"] = tax.IsFixed ? Money(tax.Rate) + "/u" : MoneyFormatter.Percent(tax.Rate, document.Locale),
                ["base"] = Money(tax.TaxableBase),
                ["amount"] = Money(tax.TaxAmount),
            }).ToList(),
            ["tax_total"] = Money(document.TaxTotal),
            ["total"] = Money(document.Total),
            ["rounding_adjustment"] = Money(document.RoundingAdjustment),
            ["has_rounding"] = document.RoundingAdjustment != 0,
            ["payments"] = document.Payments.Select(payment => (object?)new Dictionary<string, object?>
            {
                ["method"] = PrintMarkers.Clean(payment.Method),
                ["amount"] = Money(payment.Amount),
                ["tendered"] = payment.TenderedAmount is { } tendered ? Money(tendered) : string.Empty,
                ["change"] = Money(payment.ChangeAmount),
                ["reference"] = PrintMarkers.Clean(payment.Reference),
                ["has_reference"] = !string.IsNullOrWhiteSpace(payment.Reference),
                ["card_brand"] = PrintMarkers.Clean(payment.CardBrand),
                ["last4"] = PrintMarkers.Clean(payment.Last4),
                ["has_card"] = !string.IsNullOrWhiteSpace(payment.Last4),
                ["is_cash"] = payment.Kind == "CASH",
            }).ToList(),
            ["paid_total"] = Money(document.PaidTotal),
            ["change_total"] = Money(document.ChangeTotal),
            ["has_change"] = document.ChangeTotal > 0,
            ["has_credit_balance"] = document.CreditBalance is not null,
            ["credit_balance"] = document.CreditBalance is { } creditBalance ? Money(creditBalance) : string.Empty,
            ["has_layaway"] = document.Layaway is not null,
            ["layaway_total"] = document.Layaway is { } layawayTotal ? Money(layawayTotal.Total) : string.Empty,
            ["layaway_paid"] = document.Layaway is { } layawayPaid ? Money(layawayPaid.Paid) : string.Empty,
            ["layaway_balance"] = document.Layaway is { } layawayBalance ? Money(layawayBalance.Balance) : string.Empty,
            ["layaway_expires"] = document.Layaway is { } layawayExpires ? LocalTime(layawayExpires.ExpiresAt, document.TimeZone).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : string.Empty,
            ["has_loyalty"] = document.Loyalty is not null,
            ["loyalty_earned"] = document.Loyalty is { } loyaltyEarned ? loyaltyEarned.Earned.ToString(CultureInfo.InvariantCulture) : string.Empty,
            ["loyalty_balance"] = document.Loyalty is { } loyaltyBalance ? loyaltyBalance.Balance.ToString(CultureInfo.InvariantCulture) : string.Empty,
            ["qr_content"] = document.QrContent,
        };

        // The drawer only pulses when the sale is first printed, never on a copy or a voided ticket.
        data["drawer"] = document.OpensDrawer && !document.IsCopy && !document.IsVoided ? PrintMarkers.Drawer.ToString() : string.Empty;
        return data;
    }

    private static DateTime LocalTime(DateTimeOffset instant, string timeZone)
    {
        try
        {
            return TimeZoneInfo.ConvertTimeFromUtc(instant.UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(timeZone));
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return instant.UtcDateTime;
        }
    }
}
