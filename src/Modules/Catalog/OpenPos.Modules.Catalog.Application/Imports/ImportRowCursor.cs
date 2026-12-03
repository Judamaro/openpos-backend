// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Imports;

/// <summary>The keyset position of <c>GET /imports/{id}/rows</c>: the last row number returned.</summary>
/// <param name="Row">The row number.</param>
public sealed record ImportRowCursor(int Row);
