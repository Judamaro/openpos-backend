// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Setup;

/// <summary>Whether the first-run wizard has been completed.</summary>
/// <param name="SetupCompleted">True once the wizard ran.</param>
/// <param name="StepsPending">Wizard steps still pending (empty when completed).</param>
public sealed record SetupStatusDto(bool SetupCompleted, IReadOnlyList<string> StepsPending);

/// <summary>Business data collected by the wizard.</summary>
/// <param name="LegalName">Legal name.</param>
/// <param name="TradeName">Trade name.</param>
/// <param name="TaxId">Tax id as typed.</param>
/// <param name="Address">Address.</param>
/// <param name="City">City.</param>
/// <param name="CountryCode">ISO 3166-1 alpha-2 country code.</param>
/// <param name="BaseCurrency">ISO 4217 base currency.</param>
/// <param name="Timezone">IANA time zone.</param>
/// <param name="Locale">BCP 47 locale.</param>
/// <param name="PricesIncludeTax">Whether prices include tax.</param>
/// <param name="RoundingMode">Rounding mode.</param>
/// <param name="CashRoundingIncrement">Cash rounding increment.</param>
public sealed record SetupBusinessInput(
    string LegalName,
    string? TradeName,
    string TaxId,
    string? Address,
    string? City,
    string CountryCode,
    string BaseCurrency,
    string Timezone,
    string? Locale,
    bool? PricesIncludeTax,
    RoundingMode? RoundingMode,
    decimal? CashRoundingIncrement);

/// <summary>Administrator account collected by the wizard.</summary>
/// <param name="Username">Login name.</param>
/// <param name="FullName">Full name.</param>
/// <param name="Email">Email address.</param>
/// <param name="Password">Initial password.</param>
/// <param name="Pin">Quick-login PIN.</param>
public sealed record SetupAdminInput(string Username, string FullName, string? Email, string Password, string? Pin);

/// <summary>Optional data of the main branch collected by the wizard.</summary>
/// <param name="Name">Branch name.</param>
/// <param name="Address">Branch address.</param>
/// <param name="Phone">Branch phone.</param>
public sealed record SetupBranchInput(string? Name, string? Address, string? Phone);

/// <summary>Optional data of the first register collected by the wizard.</summary>
/// <param name="Name">Register name.</param>
/// <param name="TicketPrefix">Ticket prefix.</param>
public sealed record SetupRegisterInput(string? Name, string? TicketPrefix);

/// <summary>The default terminal the wizard pairs, with its device token shown once.</summary>
/// <param name="TerminalId">Identifier of the terminal.</param>
/// <param name="DeviceToken">The plain device token.</param>
public sealed record SetupDefaultTerminalDto(Guid TerminalId, string DeviceToken);

/// <summary>The result of the setup wizard.</summary>
/// <param name="SetupCompleted">True once the wizard ran.</param>
/// <param name="BranchId">The main branch.</param>
/// <param name="RegisterId">The first register.</param>
/// <param name="AdminUserId">The initial administrator.</param>
/// <param name="Terminal">The default terminal.</param>
public sealed record SetupResultDto(bool SetupCompleted, Guid BranchId, Guid RegisterId, Guid AdminUserId, SetupDefaultTerminalDto Terminal);
