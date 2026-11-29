// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Search;

/// <summary>GET /sales (TIC-03 RN-5): by ticket number, date, total, customer or the last 4 of a payment reference; cursor pagination; branch scope.</summary>
/// <param name="Criteria">The filters.</param>
public sealed record SearchSalesQuery(SaleSearchCriteria Criteria) : IQuery<CursorPage<SaleSummaryDto>>;
