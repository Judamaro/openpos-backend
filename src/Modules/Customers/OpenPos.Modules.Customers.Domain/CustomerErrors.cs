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

    /// <summary>The contact of the customer changed between the first read and the locks, so the operation did not lock what it needed: the caller retries.</summary>
    /// <returns>VERSION_MISMATCH (412).</returns>
    public static Error ContactChangedConcurrently() => Error.From(ErrorCodes.VersionMismatch, detail: "The customer was modified by someone else, retry");

    /// <summary>An anonymized customer cannot be edited any more.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error AnonymizedCustomerImmutable() => Error.From(ErrorCodes.InvalidState, detail: "An anonymized customer cannot be changed");

    /// <summary>The customer was merged into another one and cannot be changed.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error ArchivedCustomerImmutable() => Error.From(ErrorCodes.InvalidState, detail: "An archived or anonymized customer cannot be changed or merged");

    /// <summary>An archived customer cannot be anonymized by itself: the person is the customer it was merged into.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error ArchivedCustomerNotAnonymizable() => Error.From(ErrorCodes.InvalidState, detail: "The customer was merged into another one: anonymize the customer it was merged into, which anonymizes this one too");

    /// <summary>The duplicate holds store credit or loyalty points, so it cannot be merged (OFF-03 RN-4).</summary>
    /// <returns>MERGE_NOT_ALLOWED.</returns>
    public static Error MergeNotAllowed(string detail) => Error.From(ErrorCodes.MergeNotAllowed, detail: detail);

    /// <summary>The customer a merge went to by default no longer holds the phone or the e-mail that collided: the caller must choose the target.</summary>
    /// <returns>VALIDATION_FAILED on <c>merge_target_id</c>.</returns>
    public static Error MergeTargetStale() => Error.Validation("merge_target_id", "is required: the default match no longer holds", "required");

    /// <summary>The phone belongs to another customer.</summary>
    /// <returns>PHONE_TAKEN.</returns>
    public static Error PhoneTaken(Guid ownerId) => Error.From(ErrorCodes.PhoneTaken, detail: "Another customer already has this phone").WithExtension("existing_id", ownerId);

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

    /// <summary>The customer cannot have, or use, a credit account.</summary>
    /// <param name="detail">Why.</param>
    /// <returns>CREDIT_NOT_ALLOWED.</returns>
    public static Error CreditNotAllowed(string detail) => Error.From(ErrorCodes.CreditNotAllowed, detail: detail);

    /// <summary>The customer still owes (or is owed) money on its credit account, so it cannot be anonymized: the debt could not be settled afterwards.</summary>
    /// <param name="balance">The balance of the credit account.</param>
    /// <returns>CREDIT_BALANCE_OUTSTANDING.</returns>
    public static Error CreditBalanceOutstanding(decimal balance) =>
        Error.From(ErrorCodes.CreditBalanceOutstanding, detail: $"The customer has a credit balance of {Money(balance)}: settle it before anonymizing");

    /// <summary>A STORE_CREDIT payment needs an identified customer (not Consumidor final).</summary>
    /// <returns>CUSTOMER_REQUIRED.</returns>
    public static Error CreditCustomerRequired() => Error.From(ErrorCodes.CustomerRequired, detail: "Paying with store credit requires an identified customer: Consumidor final has no credit account");

    /// <summary>The charge would take the balance over the credit limit.</summary>
    /// <param name="available">What can still be charged.</param>
    /// <param name="limit">The credit limit.</param>
    /// <param name="balance">What the customer owes.</param>
    /// <returns>CREDIT_LIMIT_EXCEEDED with the extensions <c>available</c>, <c>limit</c> and <c>balance</c> (money strings).</returns>
    public static Error CreditLimitExceeded(decimal available, decimal limit, decimal balance) =>
        Error.From(ErrorCodes.CreditLimitExceeded, detail: $"The charge exceeds the credit limit: {Money(available)} available")
            .WithExtension("available", Money(available))
            .WithExtension("limit", Money(limit))
            .WithExtension("balance", Money(balance));

    /// <summary>The payment is larger than the balance owed.</summary>
    /// <param name="balance">What the customer owes.</param>
    /// <returns>CREDIT_OVERPAYMENT with the extension <c>balance</c>.</returns>
    public static Error CreditOverpayment(decimal balance) =>
        Error.From(ErrorCodes.CreditOverpayment, detail: $"The payment exceeds the balance owed ({Money(Math.Max(balance, 0m))})")
            .WithExtension("balance", Money(balance));

    /// <summary>The credit limit is not valid.</summary>
    /// <returns>VALIDATION_FAILED on <c>limit</c>.</returns>
    public static Error CreditLimitInvalid() => Error.Validation("limit", "must be zero or positive, with at most 4 decimals", "invalid");

    /// <summary>The credit payment does not exist for the customer.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error CreditPaymentNotFound() => Error.NotFound("Credit payment not found");

    /// <summary>The payment amount is not positive.</summary>
    /// <returns>VALIDATION_FAILED on <c>amount</c>.</returns>
    public static Error CreditAmountInvalid() => Error.Validation("amount", "must be greater than zero, with at most 4 decimals", "invalid");

    /// <summary>The loyalty program is not enabled.</summary>
    /// <returns>LOYALTY_DISABLED.</returns>
    public static Error LoyaltyDisabled() => Error.From(ErrorCodes.LoyaltyDisabled, detail: "The loyalty program is not enabled");

    /// <summary>The points of the request are not a positive whole number.</summary>
    /// <returns>VALIDATION_FAILED on <c>points</c>.</returns>
    public static Error PointsInvalid() => Error.Validation("points", "must be a positive whole number", "invalid");

    /// <summary>The adjustment of points is not valid (zero or out of range).</summary>
    /// <returns>VALIDATION_FAILED on <c>points</c>.</returns>
    public static Error PointsAdjustmentInvalid() => Error.Validation("points", "must be a non-zero whole number", "invalid");

    /// <summary>The customer does not have the points to redeem, or the request is below the minimum.</summary>
    /// <param name="balance">The points the customer has.</param>
    /// <param name="minimum">The fewest points that can be redeemed.</param>
    /// <param name="requested">The points asked for.</param>
    /// <returns>INSUFFICIENT_POINTS with the extensions <c>balance</c>, <c>min_points_to_redeem</c> and <c>requested</c>.</returns>
    public static Error InsufficientPoints(int balance, int minimum, int requested) =>
        Error.From(
                ErrorCodes.InsufficientPoints,
                detail: requested < minimum && requested <= balance
                    ? $"At least {minimum} points must be redeemed"
                    : $"The customer has {Math.Max(balance, 0)} points, {requested} requested")
            .WithExtension("balance", balance)
            .WithExtension("min_points_to_redeem", minimum)
            .WithExtension("requested", requested);

    /// <summary>The loyalty account cannot take the operation (anonymized customer).</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error LoyaltyNotAllowed() => Error.From(ErrorCodes.InvalidState, detail: "An anonymized or merged (archived) customer cannot hold loyalty points");

    /// <summary>Loyalty points need an identified customer (not Consumidor final).</summary>
    /// <returns>CUSTOMER_REQUIRED.</returns>
    public static Error LoyaltyCustomerRequired() => Error.From(ErrorCodes.CustomerRequired, detail: "Loyalty points need an identified customer: Consumidor final has no points");

    private static string Money(decimal value) => value.ToString("F4", CultureInfo.InvariantCulture);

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
