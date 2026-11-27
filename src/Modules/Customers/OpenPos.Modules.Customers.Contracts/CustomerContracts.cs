// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>Well-known ids of the customers created by the Customers migration.</summary>
public static class CustomerIds
{
    /// <summary>The system customer "Consumidor final": the default of every sale. It cannot be edited, anonymized or deleted.</summary>
    public static readonly Guid ConsumidorFinal = new("01930000-0000-7000-8000-00000000c001");
}

/// <summary>A customer as Sales needs it (receipt, sale header). An anonymized customer keeps its id and shows a neutral name.</summary>
public sealed record CustomerSummary(
    Guid Id,
    string DisplayName,
    string? DocumentType,
    string? DocumentNumber,
    bool IsSystem,
    bool IsAnonymized);

/// <summary>Public API of Customers. Joins the caller's transaction.</summary>
public interface ICustomerDirectory
{
    Task<CustomerSummary?> GetAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>The customers that exist among <paramref name="customerIds"/>.</summary>
    Task<IReadOnlyDictionary<Guid, CustomerSummary>> GetManyAsync(IEnumerable<Guid> customerIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// Extension point for fiscal plugins (D-03): validates and normalizes the identity document of a customer for a country (CLI-01,
/// INVALID_DOCUMENT). The core ships the rules of Colombia (CC, NIT, CE, PAS) and a permissive validator for every other country;
/// a plugin registers its own with a higher <see cref="Priority"/>.
/// </summary>
public interface ICustomerDocumentValidator
{
    /// <summary>Highest priority wins among the validators that apply to the country.</summary>
    int Priority { get; }

    bool AppliesTo(string countryCode);

    /// <summary>Returns the normalized document number (the value that is stored and compared) or INVALID_DOCUMENT.</summary>
    Result<string> Validate(string countryCode, string documentType, string documentNumber);
}
