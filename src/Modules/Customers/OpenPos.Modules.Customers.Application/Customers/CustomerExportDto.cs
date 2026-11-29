// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>The data held about one person (CLI-01 export): the customer record with its consent. Purchase history is exported by Reporting.</summary>
/// <param name="ExportedAt">When the export was produced.</param>
/// <param name="Customer">The customer record.</param>
public sealed record CustomerExportDto(DateTimeOffset ExportedAt, CustomerDto Customer);
