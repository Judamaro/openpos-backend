// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Organization.Infrastructure.Services;

internal sealed class BusinessSettingsReader(IDbSession session) : IBusinessSettingsReader
{
    public async Task<BusinessSettingsSnapshot?> GetAsync(CancellationToken cancellationToken = default)
    {
        var row = await session.QuerySingleOrDefaultAsync<Row>(
            """
            SELECT b.legal_name, b.trade_name, b.tax_id, b.address, b.city, b.country_code, b.base_currency,
                   c.minor_units, c.symbol, b.timezone, b.locale, b.prices_include_tax, b.rounding_mode,
                   b.cash_rounding_increment, b.require_discount_reason, b.logo_asset_id, b.logo_mono_asset_id,
                   b.currency_locked_at, b.version
              FROM organization.business_settings b
              JOIN organization.currencies c ON c.code = b.base_currency
            """,
            cancellationToken: cancellationToken);
        if (row is null)
        {
            return null;
        }

        return new BusinessSettingsSnapshot(
            row.LegalName,
            row.TradeName,
            row.TaxId,
            row.Address,
            row.City,
            row.CountryCode.Trim(),
            row.BaseCurrency.Trim(),
            row.MinorUnits,
            row.Symbol,
            row.Timezone,
            row.Locale,
            row.PricesIncludeTax,
            row.RoundingMode == "HALF_EVEN" ? RoundingMode.HalfEven : RoundingMode.HalfUp,
            row.CashRoundingIncrement,
            row.RequireDiscountReason,
            row.LogoAssetId,
            row.LogoMonoAssetId,
            row.CurrencyLockedAt is { } locked ? new DateTimeOffset(DateTime.SpecifyKind(locked, DateTimeKind.Utc)) : null,
            row.Version);
    }

    private sealed class Row
    {
        public string LegalName { get; set; } = string.Empty;

        public string? TradeName { get; set; }

        public string TaxId { get; set; } = string.Empty;

        public string? Address { get; set; }

        public string? City { get; set; }

        public string CountryCode { get; set; } = string.Empty;

        public string BaseCurrency { get; set; } = string.Empty;

        public int MinorUnits { get; set; }

        public string Symbol { get; set; } = string.Empty;

        public string Timezone { get; set; } = string.Empty;

        public string Locale { get; set; } = string.Empty;

        public bool PricesIncludeTax { get; set; }

        public string RoundingMode { get; set; } = string.Empty;

        public decimal? CashRoundingIncrement { get; set; }

        public bool RequireDiscountReason { get; set; }

        public Guid? LogoAssetId { get; set; }

        public Guid? LogoMonoAssetId { get; set; }

        public DateTime? CurrencyLockedAt { get; set; }

        public int Version { get; set; }
    }
}

internal sealed class CurrencyLock(IDbSession session, IClock clock) : ICurrencyLock
{
    public Task LockOnFirstSaleAsync(CancellationToken cancellationToken = default) =>
        session.ExecuteAsync(
            "UPDATE organization.business_settings SET currency_locked_at = @now WHERE currency_locked_at IS NULL",
            new { now = clock.UtcNow.UtcDateTime },
            cancellationToken);
}

internal sealed class TicketNumberAllocator(IDbSession session) : ITicketNumberAllocator
{
    public async Task<TicketNumber> AllocateAsync(Guid registerId, CancellationToken cancellationToken = default)
    {
        if (session.Transaction is null)
        {
            throw new InvalidOperationException("Ticket numbers must be allocated inside the sale transaction (otherwise the sequence could have gaps).");
        }

        var row = await session.QuerySingleOrDefaultAsync<Row>(
            "SELECT ticket_prefix, next_ticket_number FROM organization.registers WHERE id = @registerId FOR UPDATE",
            new { registerId },
            cancellationToken);
        if (row is null)
        {
            throw new DomainException(Error.NotFound("Register not found"));
        }

        await session.ExecuteAsync(
            "UPDATE organization.registers SET next_ticket_number = next_ticket_number + 1 WHERE id = @registerId",
            new { registerId },
            cancellationToken);
        return new TicketNumber(row.TicketPrefix, row.NextTicketNumber, TicketNumbering.Format(row.TicketPrefix, row.NextTicketNumber));
    }

    private sealed class Row
    {
        public string TicketPrefix { get; set; } = string.Empty;

        public long NextTicketNumber { get; set; }
    }
}

internal sealed class TerminalDirectory(IDbSession session, ITokenHasher hasher) : ITerminalDirectory
{
    private const string Select =
        """
        SELECT t.id, t.name, t.register_id, r.name AS register_name, r.branch_id, t.status
          FROM organization.terminals t
          JOIN organization.registers r ON r.id = t.register_id
        """;

    public async Task<TerminalInfo?> ResolveByDeviceTokenAsync(string deviceToken, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(deviceToken)
            ? null
            : Map(await session.QuerySingleOrDefaultAsync<Row>(Select + " WHERE t.device_token_hash = @hash", new { hash = hasher.Hash(deviceToken) }, cancellationToken));

    public async Task<TerminalInfo?> GetAsync(Guid terminalId, CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<Row>(Select + " WHERE t.id = @terminalId", new { terminalId }, cancellationToken));

    private static TerminalInfo? Map(Row? row) =>
        row is null
            ? null
            : new TerminalInfo(row.Id, row.Name, row.RegisterId, row.RegisterName, row.BranchId, row.Status == "REVOKED" ? TerminalState.Revoked : TerminalState.Active);

    private sealed class Row
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public Guid RegisterId { get; set; }

        public string RegisterName { get; set; } = string.Empty;

        public Guid BranchId { get; set; }

        public string Status { get; set; } = string.Empty;
    }
}

internal sealed class BranchDirectory(IDbSession session) : IBranchDirectory
{
    private const string BranchSelect = "SELECT id, code, name, timezone, is_main, status FROM organization.branches";

    public async Task<BranchInfo?> GetAsync(Guid branchId, CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<BranchRow>(BranchSelect + " WHERE id = @branchId", new { branchId }, cancellationToken));

    public async Task<BranchInfo?> GetMainAsync(CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<BranchRow>(BranchSelect + " WHERE is_main", cancellationToken: cancellationToken));

    public async Task<IReadOnlyList<BranchInfo>> ListAsync(CancellationToken cancellationToken = default) =>
        (await session.QueryAsync<BranchRow>(BranchSelect + " ORDER BY name", cancellationToken: cancellationToken)).Select(r => Map(r)!).ToList();

    public async Task<RegisterInfo?> GetRegisterAsync(Guid registerId, CancellationToken cancellationToken = default)
    {
        var row = await session.QuerySingleOrDefaultAsync<RegisterRow>(
            "SELECT id, branch_id, code, name, ticket_prefix, status FROM organization.registers WHERE id = @registerId",
            new { registerId },
            cancellationToken);
        return row is null ? null : new RegisterInfo(row.Id, row.BranchId, row.Code, row.Name, row.TicketPrefix, row.Status == "ACTIVE");
    }

    private static BranchInfo? Map(BranchRow? row) =>
        row is null ? null : new BranchInfo(row.Id, row.Code, row.Name, row.Timezone, row.IsMain, row.Status == "ACTIVE");

    private sealed class BranchRow
    {
        public Guid Id { get; set; }

        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string? Timezone { get; set; }

        public bool IsMain { get; set; }

        public string Status { get; set; } = string.Empty;
    }

    private sealed class RegisterRow
    {
        public Guid Id { get; set; }

        public Guid BranchId { get; set; }

        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string TicketPrefix { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;
    }
}

internal sealed class CurrencyCatalog(IDbSession session) : ICurrencyCatalog
{
    public async Task<CurrencyInfo?> FindAsync(string code, CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<Row>("SELECT code, name, minor_units, symbol FROM organization.currencies WHERE code = @code", new { code }, cancellationToken));

    public async Task<IReadOnlyList<CurrencyInfo>> ListAsync(CancellationToken cancellationToken = default) =>
        (await session.QueryAsync<Row>("SELECT code, name, minor_units, symbol FROM organization.currencies ORDER BY code", cancellationToken: cancellationToken)).Select(r => Map(r)!).ToList();

    public async Task<IReadOnlyList<DenominationInfo>> GetDenominationsAsync(string currencyCode, CancellationToken cancellationToken = default) =>
        (await session.QueryAsync<DenominationRow>(
            "SELECT currency_code, value, kind FROM organization.currency_denominations WHERE currency_code = @currencyCode ORDER BY value DESC",
            new { currencyCode },
            cancellationToken))
        .Select(r => new DenominationInfo(r.CurrencyCode.Trim(), r.Value, r.Kind == "COIN" ? DenominationKind.Coin : DenominationKind.Bill))
        .ToList();

    private static CurrencyInfo? Map(Row? row) => row is null ? null : new CurrencyInfo(row.Code.Trim(), row.Name, row.MinorUnits, row.Symbol);

    private sealed class Row
    {
        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public int MinorUnits { get; set; }

        public string Symbol { get; set; } = string.Empty;
    }

    private sealed class DenominationRow
    {
        public string CurrencyCode { get; set; } = string.Empty;

        public decimal Value { get; set; }

        public string Kind { get; set; } = string.Empty;
    }
}
