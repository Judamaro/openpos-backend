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

    /// <summary>A modifier sub-line cannot be edited, deleted or discounted directly (CAT-05 RN-5).</summary>
    /// <returns>LINE_IS_MODIFIER.</returns>
    public static Error LineIsModifier() => Error.From(ErrorCodes.LineIsModifier, detail: "A modifier line follows its parent line: change the parent line instead");

    /// <summary>The variant does not exist or was deleted.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error VariantNotFound() => Error.NotFound("Variant not found");

    /// <summary>The customer does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error CustomerNotFound() => Error.NotFound("Customer not found");

    /// <summary>The customer was anonymized and cannot be assigned.</summary>
    /// <returns>VALIDATION_FAILED on <c>customer_id</c>.</returns>
    public static Error CustomerAnonymized() => Error.Validation("customer_id", "the customer was anonymized", "customer_anonymized");

    /// <summary>The customer was merged into another one (archived) and cannot be assigned.</summary>
    /// <returns>VALIDATION_FAILED on <c>customer_id</c>.</returns>
    public static Error CustomerArchived() => Error.Validation("customer_id", "the customer was merged into another one", "customer_archived");

    /// <summary>The sale is not a DRAFT any more.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>SALE_NOT_EDITABLE.</returns>
    public static Error NotEditable(SaleStatus status) =>
        Error.From(ErrorCodes.SaleNotEditable, detail: $"The sale is {status.ToString().ToUpperInvariant()}");

    /// <summary>The sale is not PARKED, so it cannot be resumed.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>SALE_NOT_EDITABLE.</returns>
    public static Error NotParked(SaleStatus status) =>
        Error.From(ErrorCodes.SaleNotEditable, detail: $"The sale is {status.ToString().ToUpperInvariant()}, not PARKED");

    /// <summary>The parking label is longer than allowed.</summary>
    /// <param name="max">The maximum length.</param>
    /// <returns>VALIDATION_FAILED on <c>label</c>.</returns>
    public static Error LabelTooLong(int max) => Error.Validation("label", $"at most {max} characters", "too_long");

    /// <summary>The register already holds the maximum of parked sales.</summary>
    /// <param name="max">The limit.</param>
    /// <returns>PARKED_LIMIT_EXCEEDED.</returns>
    public static Error ParkedLimitExceeded(int max) => Error.From(ErrorCodes.ParkedLimitExceeded, detail: $"A register holds at most {max} parked sales");

    /// <summary>A parked sale is resumed from another register.</summary>
    /// <returns>SALE_REGISTER_MISMATCH.</returns>
    public static Error RegisterMismatch() => Error.From(ErrorCodes.SaleRegisterMismatch, detail: "A parked sale can only be resumed from a terminal of its own register");

    /// <summary>The split request is malformed (part count, empty part, unknown or repeated line).</summary>
    /// <param name="field">The offending field.</param>
    /// <param name="message">What is wrong.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error InvalidSplit(string field, string message) => Error.Validation(field, message, "invalid");

    /// <summary>The parts do not assign the exact quantity of every line.</summary>
    /// <param name="lines">One entry per line that does not add up (<c>line_id</c>, <c>quantity</c>, <c>assigned</c>).</param>
    /// <returns>SPLIT_INCOMPLETE with the <c>lines</c> extension.</returns>
    public static Error SplitIncomplete(IReadOnlyList<SplitShortfall> lines) =>
        Error.From(ErrorCodes.SplitIncomplete, detail: $"{lines.Count} line(s) are not assigned exactly")
            .WithExtension(
                "lines",
                lines.Select(line => new
                {
                    line_id = line.LineId,
                    quantity = line.Quantity.ToString("F3", CultureInfo.InvariantCulture),
                    assigned = line.Assigned.ToString("F3", CultureInfo.InvariantCulture),
                }).ToList());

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

    /// <summary>The sale already has a document discount of another source (CLI-03 RN-7).</summary>
    /// <param name="current">The source of the discount that is there.</param>
    /// <returns>DOCUMENT_DISCOUNT_TAKEN with the extension <c>source</c>.</returns>
    public static Error DocumentDiscountTaken(DocDiscountSource current) =>
        Error.From(ErrorCodes.DocumentDiscountTaken, detail: $"The sale already has a {current.ToString().ToUpperInvariant()} document discount: remove it first")
            .WithExtension("source", current.ToString().ToUpperInvariant());

    /// <summary>The sale has no discount of the source asked to remove.</summary>
    /// <param name="source">The source.</param>
    /// <returns>NOT_FOUND.</returns>
    public static Error NoDocumentDiscountOf(DocDiscountSource source) => Error.NotFound($"The sale has no {source.ToString().ToUpperInvariant()} discount");

    /// <summary>A coupon cannot be used on the sale (CLI-03 RN-6).</summary>
    /// <param name="reason">Why.</param>
    /// <returns>COUPON_INVALID with the extension <c>reason</c>.</returns>
    public static Error CouponInvalid(CouponInvalidReason reason) =>
        Error.From(ErrorCodes.CouponInvalid, detail: CouponDetail(reason)).WithExtension("reason", CouponRules.ReasonName(reason));

    /// <summary>The coupon does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error CouponNotFound() => Error.NotFound("Coupon not found");

    /// <summary>Another coupon already has the code.</summary>
    /// <returns>VALIDATION_FAILED on <c>code</c>.</returns>
    public static Error CouponCodeTaken() => Error.Validation("code", "is already in use by another coupon", "code_taken");

    /// <summary>The coupon was used by a sale and cannot be deleted.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error CouponInUse() => Error.From(ErrorCodes.InvalidState, detail: "The coupon was used by a sale: archive it instead of deleting it");

    /// <summary>Applying coupons or points needs an identified customer.</summary>
    /// <returns>CUSTOMER_REQUIRED.</returns>
    public static Error LoyaltyCustomerRequired() => Error.From(ErrorCodes.CustomerRequired, detail: "Redeeming points needs an identified customer: assign one to the sale first");

    private static string CouponDetail(CouponInvalidReason reason) =>
        reason switch
        {
            CouponInvalidReason.NotFound => "No coupon has that code",
            CouponInvalidReason.Inactive => "The coupon is not active",
            CouponInvalidReason.NotStarted => "The coupon is not valid yet",
            CouponInvalidReason.Expired => "The coupon has expired",
            CouponInvalidReason.MinPurchase => "The purchase is below the minimum of the coupon",
            CouponInvalidReason.Exhausted => "The coupon reached its maximum number of uses",
            CouponInvalidReason.CustomerRequired => "The coupon limits the uses per customer: assign an identified customer to the sale",
            _ => "The customer reached the maximum number of uses of the coupon",
        };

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

    // ----- payments (PAG-01, PAG-02) --------------------------------------------------------------------------------------------

    /// <summary>TOO_MANY_PAYMENTS: a sale accepts at most <paramref name="max"/> payments.</summary>
    /// <param name="max">The limit.</param>
    /// <returns>The error.</returns>
    public static Error TooManyPayments(int max) => Error.From(ErrorCodes.TooManyPayments, detail: $"A sale accepts at most {max} payments");

    /// <summary>PAYMENT_INSUFFICIENT: the payments do not cover the sale; <c>pending</c> carries what is missing.</summary>
    /// <param name="pending">The amount still to pay.</param>
    /// <returns>The error.</returns>
    public static Error PaymentInsufficient(decimal pending) =>
        Error.From(ErrorCodes.PaymentInsufficient, detail: $"The payments do not cover the sale: {pending.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} is still pending")
            .WithExtension("pending", pending.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>NON_CASH_OVERPAYMENT: only CASH can exceed what is pending.</summary>
    /// <param name="excess">The excess.</param>
    /// <param name="detail">An alternative detail.</param>
    /// <returns>The error.</returns>
    public static Error NonCashOverpayment(decimal excess, string? detail = null) =>
        Error.From(ErrorCodes.NonCashOverpayment, detail: detail ?? $"Card, transfer and other non-cash payments exceed the amount pending by {excess.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}")
            .WithExtension("excess", excess.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>REFERENCE_REQUIRED: the method needs a reference of 4 to 12 characters.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <param name="min">Shortest reference.</param>
    /// <param name="max">Longest reference.</param>
    /// <returns>The error.</returns>
    public static Error ReferenceRequired(int index, int min, int max) =>
        Error.From(
            ErrorCodes.ReferenceRequired,
            detail: $"payments[{index}] needs a reference of {min} to {max} characters",
            errors: [new FieldError($"payments[{index}].reference", "reference_required", $"required, {min} to {max} characters")]);

    /// <summary>TENDERED_LESS_THAN_AMOUNT: the cash handed over is less than the amount of the payment.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <returns>The error.</returns>
    public static Error TenderedLessThanAmount(int index) =>
        Error.From(
            ErrorCodes.TenderedLessThanAmount,
            detail: $"payments[{index}]: the tendered amount is less than the amount",
            errors: [new FieldError($"payments[{index}].tendered_amount", "tendered_less_than_amount", "must not be less than amount")]);

    /// <summary>VALIDATION_FAILED: a tendered amount only makes sense for CASH.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <returns>The error.</returns>
    public static Error TenderedOnlyForCash(int index) =>
        Error.Validation($"payments[{index}].tendered_amount", "only CASH payments have a tendered amount", "invalid");

    /// <summary>VALIDATION_FAILED: the amount of a payment must be positive.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <returns>The error.</returns>
    public static Error InvalidPaymentAmount(int index) =>
        Error.Validation($"payments[{index}].amount", "must be greater than zero", "invalid_amount");

    /// <summary>VALIDATION_FAILED: after the change, a cash payment would not take part in the sale.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <returns>The error.</returns>
    public static Error CashPaymentNotNeeded(int index) =>
        Error.Validation($"payments[{index}]", "the sale is already covered: this cash payment is not needed", "payment_not_needed");

    /// <summary>VALIDATION_FAILED: an unknown, inactive, out-of-branch or plugin payment method.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The error.</returns>
    public static Error PaymentMethodUnavailable(int index, string reason) =>
        Error.Validation($"payments[{index}].method_id", reason, "payment_method_unavailable");

    /// <summary>VALIDATION_FAILED: the same payment id twice, or an id that exists already.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <returns>The error.</returns>
    public static Error PaymentIdTaken(int index) => Error.Validation($"payments[{index}].id", "is already in use", "id_taken");

    /// <summary>VALIDATION_FAILED: the proof asset does not exist, or the method is not a transfer.</summary>
    /// <param name="index">Index of the payment.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The error.</returns>
    public static Error InvalidProof(int index, string reason) => Error.Validation($"payments[{index}].proof_asset_id", reason, "invalid");

    /// <summary>INVALID_STATE: only a captured payment can be refunded.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>The error.</returns>
    public static Error PaymentNotRefundable(PaymentStatus status) =>
        Error.From(ErrorCodes.InvalidState, detail: $"A payment in {status.ToString().ToUpperInvariant()} cannot be refunded");

    // ----- void (POS-06) --------------------------------------------------------------------------------------------------------

    /// <summary>VOID_AMOUNT_ABOVE_LIMIT: the total is above the void limit of whoever authorizes it.</summary>
    /// <param name="limit">The limit of the authorizer.</param>
    /// <param name="total">The total of the sale.</param>
    /// <returns>The error.</returns>
    public static Error VoidAmountAboveLimit(decimal limit, decimal total) =>
        Error.From(ErrorCodes.VoidAmountAboveLimit, detail: $"The void limit is {limit.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} and the sale is {total.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}")
            .WithExtension("limit", limit.ToString("F4", System.Globalization.CultureInfo.InvariantCulture))
            .WithExtension("total", total.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>SESSION_CLOSED: voiding a sale of a closed cash session needs <c>sales.void.closed_session</c>.</summary>
    /// <returns>The error.</returns>
    public static Error VoidSessionClosed() =>
        Error.From(ErrorCodes.SessionClosed, detail: "The sale belongs to a closed cash session: sales.void.closed_session is required");

    /// <summary>VALIDATION_FAILED: the void reason is not in the catalog.</summary>
    /// <param name="reasonCode">The code sent.</param>
    /// <returns>The error.</returns>
    public static Error UnknownVoidReason(string reasonCode) => Error.Validation("reason_code", $"unknown or inactive reason '{reasonCode}'", "unknown_reason");

    // ----- receipts (TIC-01, TIC-03) --------------------------------------------------------------------------------------------

    /// <summary>INVALID_STATE: only a COMPLETED or VOIDED sale has a receipt.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>The error.</returns>
    public static Error NoReceipt(SaleStatus status) =>
        Error.From(ErrorCodes.InvalidState, detail: $"A sale in {status.ToString().ToUpperInvariant()} has no receipt");

    /// <summary>VALIDATION_FAILED: the print status reported by the client is not PRINTED or FAILED.</summary>
    /// <returns>The error.</returns>
    public static Error InvalidPrintStatus() => Error.Validation("status", "must be PRINTED or FAILED", "invalid");

    /// <summary>DEPOSIT_TOO_LOW: the first payment of a layaway does not reach the minimum deposit (PAG-03 RN-1).</summary>
    /// <param name="minimum">The minimum deposit.</param>
    /// <param name="paid">What the request pays.</param>
    /// <param name="percent">The configured percentage.</param>
    /// <returns>DEPOSIT_TOO_LOW.</returns>
    public static Error DepositTooLow(decimal minimum, decimal paid, decimal percent) =>
        Error.From(
            ErrorCodes.DepositTooLow,
            detail: $"A layaway needs a deposit of at least {percent.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}% of the total: {minimum.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}; the payments add up to {paid.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}")
            .WithExtension("minimum", minimum.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>METHOD_NOT_ALLOWED: the payment method cannot be used for a layaway (STORE_CREDIT, PAG-03 RN-1).</summary>
    /// <param name="index">The index of the payment.</param>
    /// <param name="reason">Why.</param>
    /// <returns>METHOD_NOT_ALLOWED.</returns>
    public static Error MethodNotAllowed(int index, string reason) =>
        Error.From(ErrorCodes.MethodNotAllowed, detail: $"payments[{index}]: {reason}");

    /// <summary>SALE_NOT_PARTIALLY_PAID: the operation needs a layaway in progress.</summary>
    /// <param name="status">The status of the sale.</param>
    /// <returns>SALE_NOT_PARTIALLY_PAID.</returns>
    public static Error NotPartiallyPaid(SaleStatus status) =>
        Error.From(ErrorCodes.SaleNotPartiallyPaid, detail: $"The sale is {status.ToString().ToUpperInvariant()}, not PARTIALLY_PAID");

    /// <summary>VALIDATION_FAILED: the payments of a layaway cover the whole sale, which is a complete (PAG-03 RN-1).</summary>
    /// <returns>VALIDATION_FAILED on <c>payments</c>.</returns>
    public static Error LayawayFullyPaid() =>
        Error.Validation("payments", "the payments cover the whole sale: use complete instead of a layaway", "fully_paid");

    /// <summary>CUSTOMER_REQUIRED: a layaway needs an identified customer, not Consumidor final (PAG-03 RN-1).</summary>
    /// <returns>CUSTOMER_REQUIRED.</returns>
    public static Error LayawayCustomerRequired() =>
        Error.From(ErrorCodes.CustomerRequired, detail: "A layaway needs an identified customer: Consumidor final cannot hold a layaway");

    /// <summary>LAYAWAY_DISCOUNT_NOT_ALLOWED: a layaway cannot start with a points or coupon discount, which would only be redeemed at completion.</summary>
    /// <returns>LAYAWAY_DISCOUNT_NOT_ALLOWED.</returns>
    public static Error LayawayDiscountNotAllowed() =>
        Error.From(ErrorCodes.LayawayDiscountNotAllowed, detail: "A layaway cannot hold a points or coupon discount: remove the points or the coupon before starting a layaway");

    /// <summary>VALIDATION_FAILED: the expiry of a layaway is not in the future.</summary>
    /// <returns>VALIDATION_FAILED on <c>expires_at</c>.</returns>
    public static Error InvalidExpiry() => Error.Validation("expires_at", "must be in the future", "invalid");

    /// <summary>VALIDATION_FAILED: the expiry of a layaway is too far away.</summary>
    /// <param name="maxDays">The most days a layaway can last.</param>
    /// <returns>VALIDATION_FAILED on <c>expires_at</c>.</returns>
    public static Error ExpiryTooFar(int maxDays) => Error.Validation("expires_at", $"must be at most {maxDays} days from now", "out_of_range");

    /// <summary>VALIDATION_FAILED: a layaway cancelled needs a reason.</summary>
    /// <returns>VALIDATION_FAILED on <c>reason</c>.</returns>
    public static Error CancelReasonRequired() => Error.Validation("reason", "is required", "required");

    /// <summary>The document of a sale completed offline is not coherent (OFF-02 RN-6).</summary>
    /// <param name="detail">What does not add up.</param>
    /// <returns>SALE_INVALID.</returns>
    public static Error OfflineInvalid(string detail) => Error.From(ErrorCodes.SaleInvalid, detail: detail);
}
