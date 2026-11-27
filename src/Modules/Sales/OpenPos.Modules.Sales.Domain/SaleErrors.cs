// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>Catalog of the expected errors of the sale aggregate and of the operations around it (the codes are those of Annex C of the spec).</summary>
public static class SaleErrors
{
    /// <summary>The sale does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error SaleNotFound() => Error.NotFound("Sale not found");

    /// <summary>The line does not belong to the sale.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error LineNotFound() => Error.NotFound("Sale line not found");

    /// <summary>The variant does not exist or was deleted.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error VariantNotFound() => Error.NotFound("Variant not found");

    /// <summary>The customer does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error CustomerNotFound() => Error.NotFound("Customer not found");

    /// <summary>The customer was anonymized and cannot be assigned.</summary>
    /// <returns>VALIDATION_FAILED on <c>customer_id</c>.</returns>
    public static Error CustomerAnonymized() => Error.Validation("customer_id", "the customer was anonymized", "customer_anonymized");

    /// <summary>The sale is not a DRAFT any more.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>SALE_NOT_EDITABLE.</returns>
    public static Error NotEditable(SaleStatus status) =>
        Error.From(ErrorCodes.SaleNotEditable, detail: $"The sale is {status.ToString().ToUpperInvariant()}");

    /// <summary>The sale cannot be voided from its current status.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>SALE_NOT_VOIDABLE.</returns>
    public static Error NotVoidable(SaleStatus status) =>
        Error.From(ErrorCodes.SaleNotVoidable, detail: $"A sale in {status.ToString().ToUpperInvariant()} cannot be voided");

    /// <summary>A void needs a reason of the catalog.</summary>
    /// <returns>VOID_REASON_REQUIRED.</returns>
    public static Error VoidReasonRequired() => Error.From(ErrorCodes.VoidReasonRequired);

    /// <summary>A sale without lines cannot be completed.</summary>
    /// <returns>EMPTY_SALE.</returns>
    public static Error Empty() => Error.From(ErrorCodes.EmptySale);

    /// <summary>The sale already holds the maximum number of lines.</summary>
    /// <returns>LINE_LIMIT_EXCEEDED.</returns>
    public static Error LineLimitExceeded() => Error.From(ErrorCodes.LineLimitExceeded, detail: $"A sale holds at most {QuantityRules.MaxLines} lines");

    /// <summary>The preview received more lines than a sale can hold.</summary>
    /// <returns>LINE_LIMIT_EXCEEDED.</returns>
    public static Error PreviewLineLimitExceeded() => Error.From(ErrorCodes.LineLimitExceeded, detail: $"At most {QuantityRules.MaxLines} lines");

    /// <summary>A quantity rule was broken.</summary>
    /// <param name="detail">What is wrong with the quantity.</param>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error InvalidQuantity(string detail) => Error.From(ErrorCodes.InvalidQuantity, detail: detail);

    /// <summary>A price-embedded scale code was scanned for a product without a price.</summary>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error EmbeddedPriceWithoutPrice() => InvalidQuantity("A price-embedded code needs a product with a price");

    /// <summary>The product cannot be sold at a zero price.</summary>
    /// <param name="sku">The SKU of the product.</param>
    /// <returns>ZERO_PRICE_NOT_ALLOWED.</returns>
    public static Error ZeroPriceNotAllowed(string sku) => Error.From(ErrorCodes.ZeroPriceNotAllowed, detail: $"{sku} cannot be sold at zero price");

    /// <summary>The variant is archived.</summary>
    /// <param name="sku">The SKU of the variant.</param>
    /// <returns>VARIANT_INACTIVE.</returns>
    public static Error VariantInactive(string sku) => Error.From(ErrorCodes.VariantInactive, detail: $"{sku} is archived");

    /// <summary>No active product has the scanned code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>CODE_NOT_FOUND.</returns>
    public static Error CodeNotFound(string code) => Error.From(ErrorCodes.CodeNotFound, detail: $"No active product has the code '{code}'");

    /// <summary>The scanned code matches more than one variant.</summary>
    /// <param name="code">The code.</param>
    /// <returns>CODE_AMBIGUOUS.</returns>
    public static Error CodeAmbiguous(string code) => Error.From(ErrorCodes.CodeAmbiguous, detail: $"The code '{code}' matches more than one variant");

    /// <summary>Neither a variant id nor a code was sent.</summary>
    /// <returns>VALIDATION_FAILED on <c>variant_id</c>.</returns>
    public static Error VariantOrCodeRequired() => Error.Validation("variant_id", "send variant_id or code", "required");

    /// <summary>The unit price is out of range.</summary>
    /// <param name="field">The name of the field.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error InvalidUnitPrice(string field = "unit_price") =>
        Error.Validation(field, "must not be negative and have at most 4 decimals", "invalid_amount");

    /// <summary>The note is longer than allowed.</summary>
    /// <param name="maxLength">The maximum length.</param>
    /// <returns>VALIDATION_FAILED on <c>note</c>.</returns>
    public static Error NoteTooLong(int maxLength) => Error.Validation("note", $"must not exceed {maxLength} characters", "too_long");

    /// <summary>The client-chosen id is empty.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error EmptyId() => Error.Validation("id", "must not be empty", "invalid");

    /// <summary>The client-chosen id belongs to another sale.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error IdTaken() => Error.Validation("id", "is already in use", "id_taken");

    /// <summary>A ticket number is required to complete a sale.</summary>
    /// <returns>VALIDATION_FAILED on <c>ticket_number</c>.</returns>
    public static Error TicketNumberRequired() => Error.Validation("ticket_number", "is required", "required");

    /// <summary>The product cannot be discounted.</summary>
    /// <param name="sku">The SKU of the product.</param>
    /// <returns>PRODUCT_NOT_DISCOUNTABLE.</returns>
    public static Error ProductNotDiscountable(string sku) => Error.From(ErrorCodes.ProductNotDiscountable, detail: $"{sku} cannot be discounted");

    /// <summary>No line of the sale can take a document discount.</summary>
    /// <returns>PRODUCT_NOT_DISCOUNTABLE.</returns>
    public static Error NothingDiscountable() => Error.From(ErrorCodes.ProductNotDiscountable, detail: "No line of the sale can be discounted");

    /// <summary>The percentage is out of range.</summary>
    /// <param name="field">The name of the field.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error InvalidPercentage(string field = "value") =>
        Error.Validation(field, "a percentage must be greater than 0 and at most 100 with up to 2 decimals", "invalid_percentage");

    /// <summary>The discount amount is not positive.</summary>
    /// <param name="field">The name of the field.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error InvalidDiscountAmount(string field = "value") => Error.Validation(field, "must be greater than zero", "invalid_amount");

    /// <summary>The discount is above the value it applies to.</summary>
    /// <param name="value">The requested discount.</param>
    /// <param name="available">The value of the line or document.</param>
    /// <returns>DISCOUNT_EXCEEDS_AMOUNT.</returns>
    public static Error DiscountExceedsAmount(decimal value, decimal available) =>
        Error.From(ErrorCodes.DiscountExceedsAmount, detail: $"The discount {value:0.####} is above the value {available:0.####}");

    /// <summary>The discount needs a reason of the catalog.</summary>
    /// <returns>DISCOUNT_REASON_REQUIRED.</returns>
    public static Error DiscountReasonRequired() => Error.From(ErrorCodes.DiscountReasonRequired, detail: "Choose a reason of the discount catalog");

    /// <summary>The discount reason does not exist or is inactive.</summary>
    /// <param name="reasonCode">The reason code that was sent.</param>
    /// <returns>VALIDATION_FAILED on <c>reason_code</c>.</returns>
    public static Error UnknownDiscountReason(string reasonCode) =>
        Error.Validation("reason_code", $"unknown or inactive reason '{reasonCode}'", "unknown_reason");

    /// <summary>The discount is above the limit of the role of the actor.</summary>
    /// <param name="limit">The limit in percent.</param>
    /// <param name="requested">The effective percentage requested.</param>
    /// <returns>DISCOUNT_LIMIT_EXCEEDED with <c>limit</c> and <c>requested</c> extensions.</returns>
    public static Error DiscountLimitExceeded(decimal limit, decimal requested) =>
        Error.From(ErrorCodes.DiscountLimitExceeded, detail: $"Your limit is {limit:0.##} % and the discount is {requested:0.##} %")
            .WithExtension("limit", limit.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))
            .WithExtension("requested", requested.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Sales are created from a paired terminal.</summary>
    /// <returns>NO_OPEN_CASH_SESSION.</returns>
    public static Error TerminalRequired() =>
        Error.From(ErrorCodes.NoOpenCashSession, detail: "Sales are created from a paired terminal: it determines the register and its cash session");

    /// <summary>The register has no open cash session.</summary>
    /// <returns>NO_OPEN_CASH_SESSION.</returns>
    public static Error NoOpenCashSession() => Error.From(ErrorCodes.NoOpenCashSession, detail: "Open the cash session of the register before selling");

    /// <summary>The request is not authenticated.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error Unauthenticated() => Error.From(ErrorCodes.Unauthenticated);

    /// <summary>The business setup was not completed.</summary>
    /// <returns>SETUP_REQUIRED.</returns>
    public static Error SetupRequired() => Error.From(ErrorCodes.SetupRequired);

    /// <summary>The preview has no lines.</summary>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error PreviewWithoutLines() => Error.Validation("lines", "send at least one line", "required");

    /// <summary>A preview line has neither a variant nor a price.</summary>
    /// <param name="field">The name of the field.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error PreviewLineWithoutPrice(string field) => Error.Validation(field, "send variant_id or unit_price", "required");

    /// <summary>A body field is missing.</summary>
    /// <param name="field">The name of the field.</param>
    /// <param name="message">The message.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error Required(string field, string message = "is required") => Error.Validation(field, message, "required");
}
