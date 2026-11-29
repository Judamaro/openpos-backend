// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>The legal data of the business printed in the header of a receipt (TIC-01 RN-2).</summary>
/// <param name="LegalName">The legal name.</param>
/// <param name="TradeName">The trade name, if any.</param>
/// <param name="TaxId">The tax id (NIT).</param>
/// <param name="Address">The address.</param>
/// <param name="City">The city.</param>
/// <param name="LogoMonoAssetId">The monochrome logo asset (384 px wide) for the thermal printer.</param>
public sealed record ReceiptBusiness(string LegalName, string? TradeName, string TaxId, string? Address, string? City, Guid? LogoMonoAssetId);
