// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>The sorts a customer history page accepts; shared so the endpoint of the Customers module can document them.</summary>
public static class CustomerSalesSort
{
    /// <summary>Sort used when the client sends none: newest first.</summary>
    public const string Default = "-completed_at";

    /// <summary>Text of the OpenAPI <c>sort</c> parameter.</summary>
    public const string Description =
        "Comma-separated sort fields, at most 2; prefix a field with - for descending. Allowed: completed_at, total, ticket_number, id. Default: -completed_at.";
}
