// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Customers.Contracts;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Customers.Application.Services;

/// <summary>Normalizes what a client sends before it reaches the aggregate: phone to E.164 (+57 by default), e-mail to lower case, document through the country validator.</summary>
public sealed class CustomerInputNormalizer(IBusinessSettingsReader business, IEnumerable<ICustomerDocumentValidator> validators)
{
    /// <summary>Null for an empty value (the field is cleared); otherwise the E.164 phone, or a validation error.</summary>
    public static Result<string?> Phone(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Result<string?>.Success(null);
        }

        var phone = PhoneNumber.Create(input);
        return phone.IsFailure ? phone.Error : Result<string?>.Success(phone.Value.E164);
    }

    public static Result<string?> EmailAddress(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Result<string?>.Success(null);
        }

        var email = Email.Create(input);
        return email.IsFailure ? email.Error : Result<string?>.Success(email.Value.Value);
    }

    /// <summary>The document type and number to store, or an INVALID_DOCUMENT error. Both empty means no document.</summary>
    public async Task<Result<(string? Type, string? Number)>> DocumentAsync(string? type, string? number, CancellationToken cancellationToken)
    {
        var hasType = !string.IsNullOrWhiteSpace(type);
        var hasNumber = !string.IsNullOrWhiteSpace(number);
        if (!hasType && !hasNumber)
        {
            return Result<(string?, string?)>.Success((null, null));
        }

        if (hasType != hasNumber)
        {
            return Error.From(ErrorCodes.InvalidDocument, detail: "document_type and document_number go together");
        }

        var normalizedType = type!.Trim().ToUpperInvariant();
        var country = (await business.GetAsync(cancellationToken))?.CountryCode ?? "CO";
        var validator = validators.Where(v => v.AppliesTo(country)).OrderByDescending(v => v.Priority).FirstOrDefault();
        if (validator is null)
        {
            return Result<(string?, string?)>.Success((normalizedType, number!.Trim()));
        }

        var validated = validator.Validate(country, normalizedType, number!.Trim());
        return validated.IsFailure ? validated.Error : Result<(string?, string?)>.Success((normalizedType, validated.Value));
    }

    /// <summary>The lock keys of the unique values a customer is about to hold.</summary>
    public static IReadOnlyCollection<string> LockKeys(string? documentType, string? documentNumber, string? phoneE164, string? email)
    {
        var keys = new List<string>();
        if (documentType is not null && documentNumber is not null)
        {
            keys.Add($"customers:doc:{documentType}:{documentNumber}");
        }

        if (phoneE164 is not null)
        {
            keys.Add($"customers:phone:{phoneE164}");
        }

        if (email is not null)
        {
            keys.Add($"customers:email:{email}");
        }

        return keys;
    }
}
