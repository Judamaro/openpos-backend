// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>Catalog of the expected errors of the customer aggregate and of the operations around it (the codes are those of Annex C of the spec).</summary>
public static class CustomerErrors
{
    /// <summary>The customer does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Customer not found");

    /// <summary>The full name is missing.</summary>
    /// <returns>VALIDATION_FAILED on <c>full_name</c>.</returns>
    public static Error FullNameRequired() => Error.Validation("full_name", "is required", "required");

    /// <summary>The full name is empty or longer than 200 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>full_name</c>.</returns>
    public static Error FullNameInvalid() => Error.Validation("full_name", "is required (200 characters at most)", "required");

    /// <summary>The system customer cannot be edited.</summary>
    /// <returns>SYSTEM_CUSTOMER_IMMUTABLE.</returns>
    public static Error SystemCustomerImmutable() => Error.From(ErrorCodes.SystemCustomerImmutable, detail: "The system customer cannot be changed");

    /// <summary>The system customer cannot be anonymized.</summary>
    /// <returns>SYSTEM_CUSTOMER_IMMUTABLE.</returns>
    public static Error SystemCustomerNotAnonymizable() => Error.From(ErrorCodes.SystemCustomerImmutable, detail: "The system customer cannot be anonymized");

    /// <summary>An anonymized customer cannot be edited any more.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error AnonymizedCustomerImmutable() => Error.From(ErrorCodes.InvalidState, detail: "An anonymized customer cannot be changed");

    /// <summary>The document type and the document number must be sent together (aggregate rule).</summary>
    /// <returns>VALIDATION_FAILED on <c>document_number</c>.</returns>
    public static Error DocumentPairIncomplete() => Error.Validation("document_number", "document_type and document_number go together", "invalid");

    /// <summary>The document type or number exceeds its column length.</summary>
    /// <returns>VALIDATION_FAILED on <c>document_number</c>.</returns>
    public static Error DocumentTooLong() => Error.Validation("document_number", "is too long", "too_long");

    /// <summary>A free-text field exceeds its maximum length.</summary>
    /// <param name="field">The wire name of the field.</param>
    /// <param name="max">The maximum number of characters.</param>
    /// <returns>VALIDATION_FAILED on <paramref name="field"/>.</returns>
    public static Error FieldTooLong(string field, int max) => Error.Validation(field, $"must not exceed {max} characters", "too_long");

    /// <summary>A marketing opt-in is recorded without the version of the privacy policy that was accepted (CLI-01 RN-4).</summary>
    /// <returns>VALIDATION_FAILED on <c>privacy_policy_version</c>.</returns>
    public static Error PrivacyPolicyVersionRequired() => Error.Validation("privacy_policy_version", "is required to record the consent", "required");

    /// <summary>The requested customer id is already taken.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error IdTaken() => Error.Validation("id", "is already in use", "id_taken");

    /// <summary>The fiscal data is not a JSON object.</summary>
    /// <returns>VALIDATION_FAILED on <c>fiscal_data</c>.</returns>
    public static Error FiscalDataNotObject() => Error.Validation("fiscal_data", "must be a JSON object", "invalid");

    /// <summary>The document type and number must be sent together (document validation).</summary>
    /// <returns>INVALID_DOCUMENT.</returns>
    public static Error DocumentPairRequired() => InvalidDocument("document_type and document_number go together");

    /// <summary>The identity document is not valid for the country.</summary>
    /// <param name="detail">Why the document is not valid.</param>
    /// <returns>INVALID_DOCUMENT.</returns>
    public static Error InvalidDocument(string detail) => Error.From(ErrorCodes.InvalidDocument, detail: detail);

    /// <summary>Another customer already holds the document, phone or e-mail and the existing one is known.</summary>
    /// <param name="field"><c>document</c>, <c>phone</c> or <c>email</c>.</param>
    /// <param name="existingId">The customer that holds the value.</param>
    /// <returns>CUSTOMER_DUPLICATE with the extensions <c>existing_id</c> and <c>field</c>.</returns>
    public static Error Duplicate(string field, Guid existingId) =>
        Error.From(ErrorCodes.CustomerDuplicate, detail: $"Another customer already has this {field}")
            .WithExtension("existing_id", existingId)
            .WithExtension("field", field);

    /// <summary>A unique index rejected a concurrent write of a document, phone or e-mail.</summary>
    /// <param name="field"><c>document</c>, <c>phone</c> or <c>email</c>.</param>
    /// <returns>CUSTOMER_DUPLICATE with the extension <c>field</c>.</returns>
    public static Error DuplicateOnWrite(string field) =>
        Error.From(ErrorCodes.CustomerDuplicate, detail: $"Another customer already has this {field}").WithExtension("field", field);
}
