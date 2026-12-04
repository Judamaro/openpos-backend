// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Credit;

/// <summary>A line of the credit ledger as the API shows it.</summary>
/// <param name="Id">The line (for a payment, the <c>payment_id</c> of its receipt).</param>
/// <param name="Type">CHARGE, PAYMENT, REVERSAL or ADJUSTMENT.</param>
/// <param name="Amount">The amount: positive, except an adjustment that may be negative.</param>
/// <param name="BalanceAfter">What the customer owed after the line.</param>
/// <param name="SaleId">The sale of a charge or reversal.</param>
/// <param name="PaymentMethodId">The payment method of a payment.</param>
/// <param name="CashSessionId">The cash session that received a payment.</param>
/// <param name="Reference">The reference of a payment.</param>
/// <param name="Note">The reason of an adjustment or the note of a payment.</param>
/// <param name="CreatedAt">When the line was written.</param>
/// <param name="CreatedBy">Who wrote it.</param>
public sealed record CreditEntryDto(
    Guid Id,
    string Type,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal BalanceAfter,
    Guid? SaleId,
    Guid? PaymentMethodId,
    Guid? CashSessionId,
    string? Reference,
    string? Note,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy)
{
    /// <summary>Projects a ledger line.</summary>
    /// <param name="entry">The line.</param>
    /// <returns>The DTO.</returns>
    public static CreditEntryDto From(CustomerCreditEntry entry) =>
        new(entry.Id, TypeName(entry.Type), entry.Amount, entry.BalanceAfter, entry.SaleId, entry.PaymentMethodId, entry.CashSessionId, entry.Reference, entry.Note, entry.CreatedAt, entry.CreatedBy);

    /// <summary>The upper snake name of a ledger line type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    public static string TypeName(CreditEntryType type) => type.ToString().ToUpperInvariant();
}

/// <summary>The credit account of a customer (CLI-04 RN-6).</summary>
/// <param name="Enabled">Whether the customer may buy on credit.</param>
/// <param name="Limit">The credit limit.</param>
/// <param name="Balance">What the customer owes (negative: a credit in their favour).</param>
/// <param name="Available">What can still be charged.</param>
/// <param name="Entries">A page of the ledger, newest first.</param>
/// <param name="NextCursor">The cursor of the next page.</param>
public sealed record CreditAccountDto(
    bool Enabled,
    [property: MoneyString] decimal Limit,
    [property: MoneyString] decimal Balance,
    [property: MoneyString] decimal Available,
    IReadOnlyList<CreditEntryDto> Entries,
    string? NextCursor);

/// <summary>The credit settings of a customer after a change.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="Enabled">Whether the customer may buy on credit.</param>
/// <param name="Limit">The credit limit.</param>
/// <param name="Balance">What the customer owes.</param>
/// <param name="Available">What can still be charged.</param>
/// <param name="Version">The version of the customer (ETag).</param>
public sealed record CreditSettingsDto(
    Guid CustomerId,
    bool Enabled,
    [property: MoneyString] decimal Limit,
    [property: MoneyString] decimal Balance,
    [property: MoneyString] decimal Available,
    int Version) : IVersioned;

/// <summary>The result of an adjustment or of a payment.</summary>
/// <param name="Entry">The ledger line that was written.</param>
/// <param name="Balance">What the customer owes now.</param>
/// <param name="Available">What can still be charged.</param>
public sealed record CreditMovementDto(CreditEntryDto Entry, [property: MoneyString] decimal Balance, [property: MoneyString] decimal Available);

/// <summary>A customer of <c>GET /customers</c> with the credit data.</summary>
/// <param name="Id">The customer.</param>
/// <param name="FullName">The name.</param>
/// <param name="DocumentType">The document type.</param>
/// <param name="DocumentNumber">The document number.</param>
/// <param name="PhoneE164">The phone.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="CreditEnabled">Whether credit is enabled.</param>
/// <param name="CreditLimit">The credit limit.</param>
/// <param name="Balance">What the customer owes.</param>
public sealed record CustomerListItemDto(
    Guid Id,
    string FullName,
    string? DocumentType,
    string? DocumentNumber,
    string? PhoneE164,
    string? Email,
    bool CreditEnabled,
    [property: MoneyString] decimal CreditLimit,
    [property: MoneyString] decimal Balance);

/// <summary>The printable proof of a payment on a credit account (CLI-04 RN-7).</summary>
/// <param name="PaymentId">The payment.</param>
/// <param name="Business">The legal data of the business.</param>
/// <param name="Customer">The customer.</param>
/// <param name="Method">The payment method.</param>
/// <param name="Amount">The amount paid.</param>
/// <param name="BalanceBefore">What the customer owed before the payment.</param>
/// <param name="BalanceAfter">What the customer owes after it.</param>
/// <param name="Reference">The reference.</param>
/// <param name="Note">The note.</param>
/// <param name="ReceivedBy">The cashier that received the payment.</param>
/// <param name="CashSessionId">The cash session.</param>
/// <param name="PaidAt">When the payment was recorded.</param>
/// <param name="TimeZone">The IANA time zone of the business.</param>
/// <param name="Locale">The locale of the business.</param>
/// <param name="Currency">The currency.</param>
/// <param name="CurrencySymbol">The symbol.</param>
/// <param name="MinorUnits">The decimals of the currency.</param>
public sealed record CreditPaymentReceiptDto(
    Guid PaymentId,
    CreditReceiptBusiness Business,
    CreditReceiptCustomer Customer,
    CreditReceiptMethod? Method,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal BalanceBefore,
    [property: MoneyString] decimal BalanceAfter,
    string? Reference,
    string? Note,
    string? ReceivedBy,
    Guid? CashSessionId,
    DateTimeOffset PaidAt,
    string TimeZone,
    string Locale,
    string Currency,
    string CurrencySymbol,
    int MinorUnits);

/// <summary>The legal data of the business on a credit payment receipt.</summary>
/// <param name="LegalName">The legal name.</param>
/// <param name="TradeName">The trade name.</param>
/// <param name="TaxId">The tax id.</param>
/// <param name="Address">The address.</param>
/// <param name="City">The city.</param>
public sealed record CreditReceiptBusiness(string LegalName, string? TradeName, string TaxId, string? Address, string? City);

/// <summary>The customer on a credit payment receipt.</summary>
/// <param name="Id">The customer.</param>
/// <param name="Name">The name.</param>
/// <param name="DocumentType">The document type.</param>
/// <param name="DocumentNumber">The document number.</param>
public sealed record CreditReceiptCustomer(Guid Id, string Name, string? DocumentType, string? DocumentNumber);

/// <summary>The payment method on a credit payment receipt.</summary>
/// <param name="Id">The method.</param>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
/// <param name="Kind">The kind, upper snake.</param>
public sealed record CreditReceiptMethod(Guid Id, string Code, string Name, string Kind);
