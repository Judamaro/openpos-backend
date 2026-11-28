// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>The customer of a receipt; absent for Consumidor final.</summary>
/// <param name="Id">The customer.</param>
/// <param name="Name">The display name.</param>
/// <param name="DocumentType">The type of the identity document.</param>
/// <param name="DocumentNumber">The number of the identity document.</param>
public sealed record ReceiptCustomer(Guid Id, string Name, string? DocumentType, string? DocumentNumber);
