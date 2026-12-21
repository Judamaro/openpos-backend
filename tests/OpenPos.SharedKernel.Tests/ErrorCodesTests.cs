// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class ErrorCodesTests
{
    [Theory]
    [InlineData(ErrorCodes.ValidationFailed, ErrorType.BadRequest)]
    [InlineData(ErrorCodes.PairingCodeInvalid, ErrorType.BadRequest)]
    [InlineData(ErrorCodes.Unauthenticated, ErrorType.Unauthorized)]
    [InlineData(ErrorCodes.Forbidden, ErrorType.Forbidden)]
    [InlineData(ErrorCodes.NotFound, ErrorType.NotFound)]
    [InlineData(ErrorCodes.IdempotencyConflict, ErrorType.Conflict)]
    [InlineData(ErrorCodes.ReceiptTokenExpired, ErrorType.Gone)]
    public void TypeOf_WithKnownCode_ReturnsMappedType(string code, ErrorType expected) => Assert.Equal(expected, ErrorCodes.TypeOf(code));

    [Theory]
    [InlineData(ErrorCodes.VersionMismatch, ErrorType.PreconditionFailed)]
    [InlineData(ErrorCodes.PreconditionRequired, ErrorType.PreconditionRequired)]
    [InlineData(ErrorCodes.SetupRequired, ErrorType.Locked)]
    [InlineData(ErrorCodes.RateLimited, ErrorType.TooManyRequests)]
    [InlineData(ErrorCodes.FileTooLarge, ErrorType.PayloadTooLarge)]
    [InlineData(ErrorCodes.SensitiveDataRejected, ErrorType.Validation)]
    [InlineData(ErrorCodes.ProviderUnavailable, ErrorType.Unavailable)]
    [InlineData(ErrorCodes.PluginHookTimeout, ErrorType.GatewayTimeout)]
    public void TypeOf_WithOtherKnownCode_ReturnsMappedType(string code, ErrorType expected) => Assert.Equal(expected, ErrorCodes.TypeOf(code));

    [Fact]
    public void IsKnown_WithAnnexCCode_ReturnsTrue()
    {
        string[] annexC =
        [
            "PAIRING_CODE_INVALID", "VALIDATION_FAILED", "UNAUTHENTICATED", "INVALID_CREDENTIALS", "PIN_NOT_ALLOWED_ON_DEVICE",
            "TOKEN_STALE", "REFRESH_REUSED", "OVERRIDE_INVALID", "API_KEY_INVALID", "API_KEY_REVOKED", "FORBIDDEN", "LIMIT_EXCEEDED",
            "DISCOUNT_LIMIT_EXCEEDED", "VOID_AMOUNT_ABOVE_LIMIT", "SESSION_CLOSED", "ADJUSTMENT_APPROVAL_REQUIRED",
            "DIFFERENCE_APPROVAL_REQUIRED", "CASH_MOVEMENT_APPROVAL_REQUIRED", "NOT_FOUND", "CODE_NOT_FOUND", "PRINTER_NOT_FOUND",
            "SETUP_ALREADY_COMPLETED", "CURRENCY_LOCKED", "LAST_ADMIN", "SYSTEM_ROLE_IMMUTABLE", "USERNAME_TAKEN", "SKU_TAKEN",
            "BARCODE_TAKEN", "CATEGORY_NOT_EMPTY", "CODE_AMBIGUOUS", "JOB_ALREADY_APPLIED", "INSUFFICIENT_STOCK",
            "INITIAL_STOCK_NOT_ALLOWED", "NO_OPEN_CASH_SESSION", "SALE_NOT_EDITABLE", "SALE_NOT_VOIDABLE", "CASH_SESSION_CLOSED",
            "SESSION_ALREADY_OPEN", "OPEN_SALES_PENDING", "PENDING_PAYMENTS", "SESSION_NOT_CLOSING", "NOT_DECLARED",
            "INSUFFICIENT_CASH", "SESSION_NOT_OPEN", "CUSTOMER_DUPLICATE", "SYSTEM_CUSTOMER_IMMUTABLE", "TAX_PROFILE_IN_USE",
            "DEFAULT_PROFILE_REQUIRED", "BACKUP_IN_PROGRESS", "BACKUP_NEWER_THAN_CORE", "IDEMPOTENCY_CONFLICT",
            "RECEIPT_TOKEN_EXPIRED", "VERSION_MISMATCH", "PRECONDITION_REQUIRED", "FILE_TOO_LARGE", "INVALID_TAX_ID",
            "LOGO_TOO_LARGE", "LOGO_INVALID_TYPE", "RATE_PERIOD_OVERLAP", "BARCODE_CHECKSUM_INVALID", "ZERO_PRICE_NOT_ALLOWED",
            "CATEGORY_DEPTH_EXCEEDED", "INVALID_ENCODING", "MISSING_HEADER", "REASON_REQUIRED", "NOT_TRACKED", "INVALID_QUANTITY",
            "VARIANT_INACTIVE", "LINE_LIMIT_EXCEEDED", "DISCOUNT_EXCEEDS_AMOUNT", "DISCOUNT_REASON_REQUIRED",
            "PRODUCT_NOT_DISCOUNTABLE", "VOID_REASON_REQUIRED", "PAYMENT_INSUFFICIENT", "NON_CASH_OVERPAYMENT",
            "REFERENCE_REQUIRED", "TOO_MANY_PAYMENTS", "EMPTY_SALE", "TENDERED_LESS_THAN_AMOUNT", "SENSITIVE_DATA_REJECTED",
            "BREAKDOWN_MISMATCH", "OPENING_NOTE_REQUIRED", "DATE_RANGE_TOO_LARGE", "INVALID_DOCUMENT", "TEMPLATE_INVALID",
            "TOO_MANY_DIMENSIONS", "INVALID_METRIC", "BACKUP_CHECKSUM_MISMATCH", "DECRYPTION_FAILED", "PASSWORD_TOO_SHORT",
            "PASSWORD_COMPROMISED", "PASSWORD_CONTAINS_USERNAME", "SETUP_REQUIRED", "ACCOUNT_LOCKED", "RATE_LIMITED",
            "PIN_LOCKED_ON_TERMINAL", "PROVIDER_UNAVAILABLE", "PLUGIN_HOOK_TIMEOUT", "PASSWORD_RESET_REQUIRED", "IMPORT_TARGET_NOT_FRESH",
        ];

        foreach (var code in annexC)
        {
            Assert.True(ErrorCodes.IsKnown(code), code);
        }
    }

    [Fact]
    public void IsSensitive_WithPermission_FlagsSensitiveOnes()
    {
        Assert.True(PermissionCodes.IsSensitive(PermissionCodes.SalesVoid));
        Assert.True(PermissionCodes.IsSensitive(PermissionCodes.CatalogPricesUpdate));
        Assert.False(PermissionCodes.IsSensitive(PermissionCodes.CatalogRead));
        Assert.Equal(77, PermissionCodes.All.Count);
        Assert.True(PermissionCodes.IsSensitive(PermissionCodes.CashSessionRelease));
    }
}
