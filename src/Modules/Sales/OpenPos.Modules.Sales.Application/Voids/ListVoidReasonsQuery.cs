// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>GET /void-reasons: the catalog for the picker of the void dialog.</summary>
/// <param name="ActiveOnly">Whether to list only active reasons.</param>
public sealed record ListVoidReasonsQuery(bool ActiveOnly) : IQuery<IReadOnlyList<VoidReasonDto>>;
