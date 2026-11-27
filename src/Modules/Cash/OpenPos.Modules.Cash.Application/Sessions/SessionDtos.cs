// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Cash.Domain;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Json;

namespace OpenPos.Modules.Cash.Application.Sessions;

/// <summary>The ledger arithmetic of a session; null in the DTO while the blind close hides it.</summary>
public sealed record CashSummaryDto(
    [property: MoneyString] decimal OpeningFloat,
    [property: MoneyString] decimal CashSales,
    [property: MoneyString] decimal CashRefunds,
    [property: MoneyString] decimal MovementsIn,
    [property: MoneyString] decimal MovementsOut,
    [property: MoneyString] decimal VaultDrops,
    [property: MoneyString] decimal ExpectedCash);

/// <summary>Per payment method: what is expected (null when hidden), what the cashier declared and the difference.</summary>
public sealed record SessionMethodTotalDto(
    Guid MethodId,
    string Code,
    string Name,
    PaymentKind Kind,
    [property: MoneyString] decimal? ExpectedAmount,
    [property: MoneyString] decimal? CountedAmount,
    [property: MoneyString] decimal? Difference);

/// <summary>A cash session with its live summary (CAJ-01 <c>GET /cash-sessions/{id}</c>).</summary>
public sealed record CashSessionDto(
    Guid Id,
    Guid RegisterId,
    Guid BranchId,
    long Number,
    SessionStatus Status,
    Guid OpenedBy,
    string? OpenedByName,
    DateTimeOffset OpenedAt,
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
    string? ClosingNote,
    Guid? ApprovedBy,
    bool ExpectedHidden,
    CashSummaryDto? Summary,
    IReadOnlyList<SessionMethodTotalDto> MethodTotals,
    int Version) : IVersioned;

/// <summary>Result of <c>declare</c>: the differences between what was counted and what the ledger expects.</summary>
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

public sealed record BreakdownLine(decimal Value, int Count);

public sealed record MethodCountInput(Guid MethodId, decimal Amount);

// ----- Z report ------------------------------------------------------------------------------------------------------------------

public sealed record ZReportBusiness(string LegalName, string? TradeName, string TaxId, string? Address, string? City);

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
    [property: MoneyString] decimal FloatLeft);

public sealed record ZReportCashier(Guid CashierId, string? Name, int SalesCount, [property: MoneyString] decimal Amount);

public sealed record ZReportTax(string Name, [property: RateString] decimal Rate, [property: MoneyString] decimal TaxableBase, [property: MoneyString] decimal TaxAmount);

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
public sealed record ZReportResult(ZReportDto Report, OpenPos.Application.Abstractions.Reporting.ExportedFile? Pdf);
