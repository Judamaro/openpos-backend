// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Sessions;

/// <summary>The ledger arithmetic of a session; null in the DTO while the blind close hides it.</summary>
/// <param name="OpeningFloat">The float the session opened with.</param>
/// <param name="CashSales">The cash sales, net of change.</param>
/// <param name="CashRefunds">The refunds paid in cash.</param>
/// <param name="MovementsIn">The money put in the drawer.</param>
/// <param name="MovementsOut">The money taken out of the drawer.</param>
/// <param name="VaultDrops">The withdrawals to the vault.</param>
/// <param name="ExpectedCash">The expected cash.</param>
/// <param name="CustomerCreditPayments">The payments received in cash on customer credit accounts (CLI-04).</param>
public sealed record CashSummaryDto(
    [property: MoneyString] decimal OpeningFloat,
    [property: MoneyString] decimal CashSales,
    [property: MoneyString] decimal CashRefunds,
    [property: MoneyString] decimal MovementsIn,
    [property: MoneyString] decimal MovementsOut,
    [property: MoneyString] decimal VaultDrops,
    [property: MoneyString] decimal ExpectedCash,
    [property: MoneyString] decimal CustomerCreditPayments = 0m);

/// <summary>Per payment method: what is expected (null when hidden), what the cashier declared and the difference.</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Code">The stable code.</param>
/// <param name="Name">The display name.</param>
/// <param name="Kind">The kind of the payment method.</param>
/// <param name="ExpectedAmount">The expected amount.</param>
/// <param name="CountedAmount">The amount the cashier counted.</param>
/// <param name="Difference">Counted minus expected.</param>
public sealed record SessionMethodTotalDto(
    Guid MethodId,
    string Code,
    string Name,
    PaymentKind Kind,
    [property: MoneyString] decimal? ExpectedAmount,
    [property: MoneyString] decimal? CountedAmount,
    [property: MoneyString] decimal? Difference);

/// <summary>A cash session with its live summary (CAJ-01 <c>GET /cash-sessions/{id}</c>).</summary>
/// <param name="Id">The id.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="RegisterName">The current name of the register; null when it cannot be resolved.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="Number">The sequential number.</param>
/// <param name="Status">The status.</param>
/// <param name="OpenedBy">The user that opened the session.</param>
/// <param name="OpenedByName">The display name of the user that opened the session.</param>
/// <param name="OpenedAt">When the session was opened.</param>
/// <param name="HolderId">The cashier the session belongs to now (who sells in it), or <c>null</c> while it is released.</param>
/// <param name="HolderName">The display name of the holder.</param>
/// <param name="OpeningFloat">The float the session opened with.</param>
/// <param name="OpeningBreakdown">The opening float by denomination.</param>
/// <param name="SuggestedFloat">The float that was suggested when opening.</param>
/// <param name="OpeningNote">The note that explains a float that differs from the suggested one.</param>
/// <param name="AllowShared">Whether other cashiers may sell in the session.</param>
/// <param name="BlindClose">Whether the expected amounts stay hidden until the session is closed.</param>
/// <param name="ClosingTolerance">The closing tolerance.</param>
/// <param name="Currency">The ISO currency code.</param>
/// <param name="ClosingStartedAt">When the closing started.</param>
/// <param name="Declared">Whether the count was declared.</param>
/// <param name="CountedCash">The cash the cashier counted.</param>
/// <param name="ClosingBreakdown">The counted cash by denomination.</param>
/// <param name="FloatLeft">The float left in the drawer for the next session.</param>
/// <param name="ClosedBy">The user that closed the session.</param>
/// <param name="ClosedByName">The display name of the user that closed the session.</param>
/// <param name="ClosedAt">When the session was closed.</param>
/// <param name="ExpectedCash">The expected cash.</param>
/// <param name="CashDifference">Counted minus expected cash.</param>
/// <param name="DifferenceBeforeLateSync">The difference the session closed with, kept when an operation queued offline arrived after the closing; <c>null</c> otherwise (OFF-02 RN-9).</param>
/// <param name="ClosingNote">The note that explains the closing difference.</param>
/// <param name="ApprovedBy">The user that approved the closing difference, or <c>null</c>.</param>
/// <param name="ExpectedHidden">Whether the expected amounts are hidden by the blind close.</param>
/// <param name="Summary">The live summary, or <c>null</c> while the blind close hides it.</param>
/// <param name="MethodTotals">The totals per payment method.</param>
/// <param name="Version">The version for optimistic concurrency.</param>
public sealed record CashSessionDto(
    Guid Id,
    Guid RegisterId,
    string? RegisterName,
    Guid BranchId,
    long Number,
    SessionStatus Status,
    Guid OpenedBy,
    string? OpenedByName,
    DateTimeOffset OpenedAt,
    Guid? HolderId,
    string? HolderName,
    [property: MoneyString] decimal OpeningFloat,
    IReadOnlyDictionary<string, int>? OpeningBreakdown,
    [property: MoneyString] decimal? SuggestedFloat,
    string? OpeningNote,
    bool AllowShared,
    bool BlindClose,
    [property: MoneyString] decimal ClosingTolerance,
    string Currency,
    DateTimeOffset? ClosingStartedAt,
    bool Declared,
    [property: MoneyString] decimal? CountedCash,
    IReadOnlyDictionary<string, int>? ClosingBreakdown,
    [property: MoneyString] decimal? FloatLeft,
    Guid? ClosedBy,
    string? ClosedByName,
    DateTimeOffset? ClosedAt,
    [property: MoneyString] decimal? ExpectedCash,
    [property: MoneyString] decimal? CashDifference,
    [property: MoneyString] decimal? DifferenceBeforeLateSync,
    string? ClosingNote,
    Guid? ApprovedBy,
    bool ExpectedHidden,
    CashSummaryDto? Summary,
    IReadOnlyList<SessionMethodTotalDto> MethodTotals,
    int Version) : IVersioned;

/// <summary>Result of <c>declare</c>: the differences between what was counted and what the ledger expects.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="Status">The status.</param>
/// <param name="ExpectedCash">The expected cash.</param>
/// <param name="CountedCash">The cash the cashier counted.</param>
/// <param name="CashDifference">Counted minus expected cash.</param>
/// <param name="Tolerance">The closing tolerance.</param>
/// <param name="OutOfTolerance">Whether the difference is beyond the tolerance.</param>
/// <param name="FloatLeft">The float left in the drawer for the next session.</param>
/// <param name="VaultDrop">The cash withdrawn to the vault when closing.</param>
/// <param name="Methods">The per-method rows.</param>
/// <param name="Version">The version for optimistic concurrency.</param>
public sealed record DeclareResultDto(
    Guid SessionId,
    SessionStatus Status,
    [property: MoneyString] decimal ExpectedCash,
    [property: MoneyString] decimal CountedCash,
    [property: MoneyString] decimal CashDifference,
    [property: MoneyString] decimal Tolerance,
    bool OutOfTolerance,
    [property: MoneyString] decimal FloatLeft,
    [property: MoneyString] decimal VaultDrop,
    IReadOnlyList<SessionMethodTotalDto> Methods,
    int Version) : IVersioned;

/// <summary>One denomination of a cash breakdown as a client sends it.</summary>
/// <param name="Value">The value of the denomination.</param>
/// <param name="Count">The number of pieces.</param>
public sealed record BreakdownLine(decimal Value, int Count);

/// <summary>What the cashier counted for one non-cash payment method.</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Amount">The amount.</param>
public sealed record MethodCountInput(Guid MethodId, decimal Amount);

// ----- Z report ------------------------------------------------------------------------------------------------------------------

/// <summary>The business data printed in the header of the Z report.</summary>
/// <param name="LegalName">The legal name.</param>
/// <param name="TradeName">The trade name.</param>
/// <param name="TaxId">The tax id.</param>
/// <param name="Address">The postal address.</param>
/// <param name="City">The city.</param>
public sealed record ZReportBusiness(string LegalName, string? TradeName, string TaxId, string? Address, string? City);

/// <summary>The session section of the Z report.</summary>
/// <param name="Id">The id.</param>
/// <param name="Number">The sequential number.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="RegisterName">The display name of the register.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="BranchName">The display name of the branch.</param>
/// <param name="OpenedAt">When the session was opened.</param>
/// <param name="ClosedAt">When the session was closed.</param>
/// <param name="OpenedBy">The user that opened the session.</param>
/// <param name="OpenedByName">The display name of the user that opened the session.</param>
/// <param name="ClosedBy">The user that closed the session.</param>
/// <param name="ClosedByName">The display name of the user that closed the session.</param>
/// <param name="ApprovedBy">The user that approved the closing difference, or <c>null</c>.</param>
/// <param name="ApprovedByName">The display name of the approver.</param>
/// <param name="OpeningNote">The note that explains a float that differs from the suggested one.</param>
/// <param name="ClosingNote">The note that explains the closing difference.</param>
public sealed record ZReportSession(
    Guid Id,
    long Number,
    Guid RegisterId,
    string? RegisterName,
    Guid BranchId,
    string? BranchName,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    Guid OpenedBy,
    string? OpenedByName,
    Guid? ClosedBy,
    string? ClosedByName,
    Guid? ApprovedBy,
    string? ApprovedByName,
    string? OpeningNote,
    string? ClosingNote);

/// <summary>The cash section of the Z report.</summary>
/// <param name="OpeningFloat">The float the session opened with.</param>
/// <param name="CashSales">The cash sales, net of change.</param>
/// <param name="CashRefunds">The refunds paid in cash.</param>
/// <param name="MovementsIn">The money put in the drawer.</param>
/// <param name="MovementsOut">The money taken out of the drawer.</param>
/// <param name="ExpectedCash">The expected cash.</param>
/// <param name="CountedCash">The cash the cashier counted.</param>
/// <param name="CashDifference">Counted minus expected cash.</param>
/// <param name="Tolerance">The closing tolerance.</param>
/// <param name="OutOfTolerance">Whether the difference is beyond the tolerance.</param>
/// <param name="VaultDrop">The cash withdrawn to the vault when closing.</param>
/// <param name="FloatLeft">The float left in the drawer for the next session.</param>
/// <param name="CustomerCreditPayments">The payments received in cash on customer credit accounts (CLI-04), an income of the drawer.</param>
public sealed record ZReportCash(
    [property: MoneyString] decimal OpeningFloat,
    [property: MoneyString] decimal CashSales,
    [property: MoneyString] decimal CashRefunds,
    [property: MoneyString] decimal MovementsIn,
    [property: MoneyString] decimal MovementsOut,
    [property: MoneyString] decimal ExpectedCash,
    [property: MoneyString] decimal CountedCash,
    [property: MoneyString] decimal CashDifference,
    [property: MoneyString] decimal Tolerance,
    bool OutOfTolerance,
    [property: MoneyString] decimal VaultDrop,
    [property: MoneyString] decimal FloatLeft,
    [property: MoneyString] decimal CustomerCreditPayments = 0m);

/// <summary>What one cashier sold in the session.</summary>
/// <param name="CashierId">The cashier.</param>
/// <param name="Name">The display name.</param>
/// <param name="SalesCount">The number of sales.</param>
/// <param name="Amount">The amount.</param>
public sealed record ZReportCashier(Guid CashierId, string? Name, int SalesCount, [property: MoneyString] decimal Amount);

/// <summary>One tax line of the Z report.</summary>
/// <param name="Name">The display name.</param>
/// <param name="Rate">The tax rate.</param>
/// <param name="TaxableBase">The taxable base.</param>
/// <param name="TaxAmount">The tax amount.</param>
public sealed record ZReportTax(string Name, [property: RateString] decimal Rate, [property: MoneyString] decimal TaxableBase, [property: MoneyString] decimal TaxAmount);

/// <summary>The sales section of the Z report.</summary>
/// <param name="SalesCount">The number of sales.</param>
/// <param name="GrossTotal">The gross total of the sales.</param>
/// <param name="DiscountsTotal">The total discounts.</param>
/// <param name="Taxes">The taxes by rate.</param>
/// <param name="VoidsCount">The number of voided sales.</param>
/// <param name="VoidsAmount">The total of the voided sales.</param>
/// <param name="FirstTicketNumber">The first ticket number of the session.</param>
/// <param name="LastTicketNumber">The last ticket number of the session.</param>
/// <param name="SoldByCashier">The sales of each cashier.</param>
public sealed record ZReportSales(
    int SalesCount,
    [property: MoneyString] decimal GrossTotal,
    [property: MoneyString] decimal DiscountsTotal,
    IReadOnlyList<ZReportTax> Taxes,
    int VoidsCount,
    [property: MoneyString] decimal VoidsAmount,
    string? FirstTicketNumber,
    string? LastTicketNumber,
    IReadOnlyList<ZReportCashier> SoldByCashier);

/// <summary>The Z report of a closed session (CAJ-02 RN-7): the data of the JSON response and of the PDF (TIC-01 RN-7 prints it).</summary>
/// <param name="GeneratedAt">When the report was generated.</param>
/// <param name="Currency">The ISO currency code.</param>
/// <param name="CurrencyMinorUnits">The decimal places of the currency.</param>
/// <param name="Timezone">The IANA time zone of the business.</param>
/// <param name="Business">The business data printed in the header.</param>
/// <param name="Session">The session.</param>
/// <param name="Cash">The cash section.</param>
/// <param name="Methods">The per-method rows.</param>
/// <param name="Sales">The sales section.</param>
/// <param name="Movements">The cash movements.</param>
public sealed record ZReportDto(
    DateTimeOffset GeneratedAt,
    string Currency,
    int CurrencyMinorUnits,
    string Timezone,
    ZReportBusiness Business,
    ZReportSession Session,
    ZReportCash Cash,
    IReadOnlyList<SessionMethodTotalDto> Methods,
    ZReportSales Sales,
    IReadOnlyList<Movements.CashMovementDto> Movements);

/// <summary>The Z report in the format that was asked for: JSON data, or the rendered PDF.</summary>
/// <param name="Report">The report data.</param>
/// <param name="Pdf">The rendered PDF, or <c>null</c> for JSON.</param>
public sealed record ZReportResult(ZReportDto Report, OpenPos.Application.Abstractions.Reporting.ExportedFile? Pdf);
