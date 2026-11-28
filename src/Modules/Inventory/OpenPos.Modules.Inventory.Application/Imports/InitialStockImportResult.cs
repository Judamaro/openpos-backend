// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Imports;

/// <summary>The outcome of a successful initial-stock import.</summary>
/// <param name="ImportId">Identifier of the import, used as the source of its movements.</param>
/// <param name="Rows">Number of data rows in the file.</param>
/// <param name="Applied">Number of rows applied.</param>
public sealed record InitialStockImportResult(Guid ImportId, int Rows, int Applied);
