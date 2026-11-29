// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Settings;

/// <summary>Gets the business settings.</summary>
public sealed record GetBusinessSettingsQuery : IQuery<BusinessSettingsDto>;

/// <summary>PATCH of the business settings guarded by <c>If-Match</c> (spec CFG-01).</summary>
/// <param name="ExpectedVersion">The version the client read.</param>
/// <param name="Patch">The fields to change.</param>
public sealed record UpdateBusinessSettingsCommand(int ExpectedVersion, BusinessSettingsPatch Patch) : ICommand<BusinessSettingsDto>;

/// <summary>PUT of the business logo (PNG, JPG or SVG up to 1 MB).</summary>
/// <param name="Content">The uploaded bytes.</param>
public sealed record UploadLogoCommand(byte[] Content) : ICommand<LogoDto>;

/// <summary>Lists the ISO 4217 currencies.</summary>
public sealed record ListCurrenciesQuery : IQuery<IReadOnlyList<CurrencyInfo>>;

/// <summary>Gets the bills and coins of a currency.</summary>
/// <param name="CurrencyCode">ISO 4217 code.</param>
public sealed record GetDenominationsQuery(string CurrencyCode) : IQuery<IReadOnlyList<DenominationInfo>>;
