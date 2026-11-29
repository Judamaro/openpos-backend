// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Services;

/// <summary>Normalizes what a client sends before it reaches the aggregate: phone to E.164 (+57 by default), e-mail to lower case, document through the country validator.</summary>
/// <param name="business">Reads the business settings (the country that picks the document validator).</param>
/// <param name="validators">The document validators; the one with the highest priority that applies to the country wins.</param>
internal sealed class CustomerInputNormalizer(IBusinessSettingsReader business, IEnumerable<ICustomerDocumentValidator> validators)
{
    /// <summary>Null for an empty value (the field is cleared); otherwise the E.164 phone, or a validation error.</summary>
    /// <param name="input">The phone as typed.</param>
    /// <returns>The normalized phone, <c>null</c> to clear it, or a validation error.</returns>
    public static Result<string?> Phone(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Result<string?>.Success(null);
        }

        Result<PhoneNumber> phone = PhoneNumber.Create(input);
        return phone.IsFailure ? phone.Error : Result<string?>.Success(phone.Value.E164);
    }

    /// <summary>Null for an empty value (the field is cleared); otherwise the e-mail in lower case, or a validation error.</summary>
    /// <param name="input">The e-mail as typed.</param>
    /// <returns>The normalized e-mail, <c>null</c> to clear it, or a validation error.</returns>
    public static Result<string?> EmailAddress(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Result<string?>.Success(null);
        }

        Result<Email> email = Email.Create(input);
        return email.IsFailure ? email.Error : Result<string?>.Success(email.Value.Value);
    }

    /// <summary>The document type and number to store, or an INVALID_DOCUMENT error. Both empty means no document.</summary>
    /// <param name="type">The document type as typed.</param>
    /// <param name="number">The document number as typed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The normalized pair, or INVALID_DOCUMENT.</returns>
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
            return CustomerErrors.DocumentPairRequired();
        }

        var normalizedType = type!.Trim().ToUpperInvariant();
        var country = (await business.GetAsync(cancellationToken))?.CountryCode ?? "CO";
        ICustomerDocumentValidator? validator = validators.Where(validator => validator.AppliesTo(country)).OrderByDescending(validator => validator.Priority).FirstOrDefault();
        if (validator is null)
        {
            return Result<(string?, string?)>.Success((normalizedType, number!.Trim()));
        }

        Result<string> validated = validator.Validate(country, normalizedType, number!.Trim());
        return validated.IsFailure ? validated.Error : Result<(string?, string?)>.Success((normalizedType, validated.Value));
    }

    /// <summary>The lock keys of the unique values a customer is about to hold.</summary>
    /// <param name="documentType">The document type.</param>
    /// <param name="documentNumber">The document number.</param>
    /// <param name="phoneE164">The phone in E.164 format.</param>
    /// <param name="email">The e-mail address.</param>
    /// <returns>One key per value that is present.</returns>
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
