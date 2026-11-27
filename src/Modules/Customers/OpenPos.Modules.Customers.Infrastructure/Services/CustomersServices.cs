// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Modules.Customers.Contracts;
using OpenPos.Modules.Customers.Domain;
using OpenPos.Modules.Customers.Infrastructure.Persistence;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>
/// The document rules of Colombia (CLI-01): CC (6 to 10 digits), NIT (the check digit is verified by the business tax id validator),
/// CE (5 to 10 digits) and PAS (5 to 20 letters or digits). Fiscal plugins replace it with a higher priority.
/// </summary>
internal sealed partial class ColombiaDocumentValidator(IEnumerable<ITaxIdValidator> taxIdValidators) : ICustomerDocumentValidator
{
    public int Priority => 100;

    public bool AppliesTo(string countryCode) => string.Equals(countryCode, "CO", StringComparison.OrdinalIgnoreCase);

    public Result<string> Validate(string countryCode, string documentType, string documentNumber)
    {
        switch (documentType)
        {
            case "CC":
                var cc = Strip(documentNumber);
                return DigitsOnly().IsMatch(cc) && cc.Length is >= 6 and <= 10 ? cc : Invalid("A cédula (CC) has 6 to 10 digits");
            case "NIT":
                var nit = taxIdValidators.Where(v => v.AppliesTo("CO")).OrderByDescending(v => v.Priority).FirstOrDefault()?.Validate("CO", documentNumber.Trim());
                return nit is null || nit.IsSuccess ? nit?.Value ?? documentNumber.Trim() : Invalid(nit.Error.Detail ?? "The NIT is not valid");
            case "CE":
                var ce = Strip(documentNumber);
                return DigitsOnly().IsMatch(ce) && ce.Length is >= 5 and <= 10 ? ce : Invalid("A cédula de extranjería (CE) has 5 to 10 digits");
            case "PAS":
                var passport = Strip(documentNumber).ToUpperInvariant();
                return AlphaNumeric().IsMatch(passport) && passport.Length is >= 5 and <= 20 ? passport : Invalid("A passport (PAS) has 5 to 20 letters or digits");
            default:
                return Invalid("The document type must be CC, NIT, CE or PAS");
        }
    }

    private static string Strip(string value) => new(value.Where(c => c is not (' ' or '.' or '-')).ToArray());

    private static Error Invalid(string detail) => Error.From(ErrorCodes.InvalidDocument, detail: detail);

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex DigitsOnly();

    [GeneratedRegex("^[A-Za-z0-9]+$")]
    private static partial Regex AlphaNumeric();
}

/// <summary>Any other country: a plausible document (letters, digits and dashes, 3 to 30 characters) uppercased.</summary>
internal sealed partial class GenericDocumentValidator : ICustomerDocumentValidator
{
    public int Priority => 0;

    public bool AppliesTo(string countryCode) => true;

    public Result<string> Validate(string countryCode, string documentType, string documentNumber)
    {
        var number = documentNumber.Trim().ToUpperInvariant();
        return Pattern().IsMatch(number) ? number : Error.From(ErrorCodes.InvalidDocument, detail: "The document must have 3 to 30 letters, digits or dashes");
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{2,29}$")]
    private static partial Regex Pattern();
}

/// <summary><see cref="ICustomerDirectory"/> over the module's own table.</summary>
internal sealed class CustomerDirectory(CustomersDbContext db) : ICustomerDirectory
{
    public async Task<CustomerSummary?> GetAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        (await db.Customers.AsNoTracking().Where(c => c.Id == customerId).ToListAsync(cancellationToken)).Select(ToSummary).SingleOrDefault();

    public async Task<IReadOnlyDictionary<Guid, CustomerSummary>> GetManyAsync(IEnumerable<Guid> customerIds, CancellationToken cancellationToken = default)
    {
        var ids = customerIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, CustomerSummary>();
        }

        var rows = await db.Customers.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);
        return rows.ToDictionary(c => c.Id, ToSummary);
    }

    private static CustomerSummary ToSummary(Customer c) => new(c.Id, c.FullName, c.DocumentType, c.DocumentNumber, c.IsSystem, c.IsAnonymized);
}

/// <summary>Maps the unique-index races (two simultaneous creations that slipped past the advisory locks) to CUSTOMER_DUPLICATE.</summary>
internal sealed class CustomersUniqueViolationMapper : IExceptionMapper
{
    public Error? Map(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "ix_customers_document_type_document_number" => Error.From(ErrorCodes.CustomerDuplicate, detail: "Another customer already has this document").WithExtension("field", "document"),
            "ix_customers_phone_e164" => Error.From(ErrorCodes.CustomerDuplicate, detail: "Another customer already has this phone").WithExtension("field", "phone"),
            "ix_customers_email_lower" => Error.From(ErrorCodes.CustomerDuplicate, detail: "Another customer already has this email").WithExtension("field", "email"),
            "pk_customers" => Error.Validation("id", "is already in use", "id_taken"),
            _ => null,
        };
    }
}
