// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel;

/// <summary>Stable error code catalog (spec Annex C). Each code maps to an <see cref="ErrorType"/> which determines its HTTP status.</summary>
public static class ErrorCodes
{
    /// <summary>Error code <c>PAIRING_CODE_INVALID</c> (pairing code invalid); maps to <see cref="ErrorType.BadRequest"/>.</summary>
    public const string PairingCodeInvalid = "PAIRING_CODE_INVALID";

    /// <summary>Error code <c>VALIDATION_FAILED</c> (validation failed); maps to <see cref="ErrorType.BadRequest"/>.</summary>
    public const string ValidationFailed = "VALIDATION_FAILED";

    /// <summary>Error code <c>UNAUTHENTICATED</c> (unauthenticated); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string Unauthenticated = "UNAUTHENTICATED";

    /// <summary>Error code <c>INVALID_CREDENTIALS</c> (invalid credentials); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string InvalidCredentials = "INVALID_CREDENTIALS";

    /// <summary>Error code <c>PIN_NOT_ALLOWED_ON_DEVICE</c> (pin not allowed on device); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string PinNotAllowedOnDevice = "PIN_NOT_ALLOWED_ON_DEVICE";

    /// <summary>Error code <c>TOKEN_STALE</c> (token stale); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string TokenStale = "TOKEN_STALE";

    /// <summary>Error code <c>REFRESH_REUSED</c> (refresh reused); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string RefreshReused = "REFRESH_REUSED";

    /// <summary>Error code <c>OVERRIDE_INVALID</c> (override invalid); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string OverrideInvalid = "OVERRIDE_INVALID";

    /// <summary>Error code <c>API_KEY_INVALID</c> (api key invalid); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string ApiKeyInvalid = "API_KEY_INVALID";

    /// <summary>Error code <c>API_KEY_REVOKED</c> (api key revoked); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string ApiKeyRevoked = "API_KEY_REVOKED";

    /// <summary>Error code <c>FORBIDDEN</c> (forbidden); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string Forbidden = "FORBIDDEN";

    /// <summary>Error code <c>LIMIT_EXCEEDED</c> (limit exceeded); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string LimitExceeded = "LIMIT_EXCEEDED";

    /// <summary>Error code <c>DISCOUNT_LIMIT_EXCEEDED</c> (discount limit exceeded); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string DiscountLimitExceeded = "DISCOUNT_LIMIT_EXCEEDED";

    /// <summary>Error code <c>VOID_AMOUNT_ABOVE_LIMIT</c> (void amount above limit); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string VoidAmountAboveLimit = "VOID_AMOUNT_ABOVE_LIMIT";

    /// <summary>Error code <c>SESSION_CLOSED</c> (session closed); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string SessionClosed = "SESSION_CLOSED";

    /// <summary>Error code <c>ADJUSTMENT_APPROVAL_REQUIRED</c> (adjustment approval required); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string AdjustmentApprovalRequired = "ADJUSTMENT_APPROVAL_REQUIRED";

    /// <summary>Error code <c>DIFFERENCE_APPROVAL_REQUIRED</c> (difference approval required); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string DifferenceApprovalRequired = "DIFFERENCE_APPROVAL_REQUIRED";

    /// <summary>Error code <c>CASH_MOVEMENT_APPROVAL_REQUIRED</c> (cash movement approval required); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string CashMovementApprovalRequired = "CASH_MOVEMENT_APPROVAL_REQUIRED";

    /// <summary>Error code <c>NOT_FOUND</c> (not found); maps to <see cref="ErrorType.NotFound"/>.</summary>
    public const string NotFound = "NOT_FOUND";

    /// <summary>Error code <c>CODE_NOT_FOUND</c> (code not found); maps to <see cref="ErrorType.NotFound"/>.</summary>
    public const string CodeNotFound = "CODE_NOT_FOUND";

    /// <summary>Error code <c>PRINTER_NOT_FOUND</c> (printer not found); maps to <see cref="ErrorType.NotFound"/>.</summary>
    public const string PrinterNotFound = "PRINTER_NOT_FOUND";

    /// <summary>Error code <c>SETUP_ALREADY_COMPLETED</c> (setup already completed); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SetupAlreadyCompleted = "SETUP_ALREADY_COMPLETED";

    /// <summary>Error code <c>CURRENCY_LOCKED</c> (currency locked); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CurrencyLocked = "CURRENCY_LOCKED";

    /// <summary>Error code <c>LAST_ADMIN</c> (last admin); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string LastAdmin = "LAST_ADMIN";

    /// <summary>Error code <c>SYSTEM_ROLE_IMMUTABLE</c> (system role immutable); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SystemRoleImmutable = "SYSTEM_ROLE_IMMUTABLE";

    /// <summary>Error code <c>USERNAME_TAKEN</c> (username taken); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string UsernameTaken = "USERNAME_TAKEN";

    /// <summary>Error code <c>SKU_TAKEN</c> (sku taken); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SkuTaken = "SKU_TAKEN";

    /// <summary>Error code <c>BARCODE_TAKEN</c> (barcode taken); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BarcodeTaken = "BARCODE_TAKEN";

    /// <summary>Error code <c>CATEGORY_NOT_EMPTY</c> (category not empty); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CategoryNotEmpty = "CATEGORY_NOT_EMPTY";

    /// <summary>Error code <c>CODE_AMBIGUOUS</c> (code ambiguous); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CodeAmbiguous = "CODE_AMBIGUOUS";

    /// <summary>Error code <c>JOB_ALREADY_APPLIED</c> (job already applied); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string JobAlreadyApplied = "JOB_ALREADY_APPLIED";

    /// <summary>Error code <c>JOB_NOT_VALIDATED</c> (job not validated); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string JobNotValidated = "JOB_NOT_VALIDATED";

    /// <summary>Error code <c>INVALID_STATE</c> (invalid state); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string InvalidState = "INVALID_STATE";

    /// <summary>Error code <c>CODE_TAKEN</c> (code taken); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CodeTaken = "CODE_TAKEN";

    /// <summary>Error code <c>INSUFFICIENT_STOCK</c> (insufficient stock); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string InsufficientStock = "INSUFFICIENT_STOCK";

    /// <summary>Error code <c>INITIAL_STOCK_NOT_ALLOWED</c> (initial stock not allowed); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string InitialStockNotAllowed = "INITIAL_STOCK_NOT_ALLOWED";

    /// <summary>Error code <c>NO_OPEN_CASH_SESSION</c> (no open cash session); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string NoOpenCashSession = "NO_OPEN_CASH_SESSION";

    /// <summary>Error code <c>SALE_NOT_EDITABLE</c> (sale not editable); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SaleNotEditable = "SALE_NOT_EDITABLE";

    /// <summary>Error code <c>SALE_NOT_VOIDABLE</c> (sale not voidable); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SaleNotVoidable = "SALE_NOT_VOIDABLE";

    /// <summary>Error code <c>CASH_SESSION_CLOSED</c> (cash session closed); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CashSessionClosed = "CASH_SESSION_CLOSED";

    /// <summary>Error code <c>SESSION_ALREADY_OPEN</c> (session already open); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SessionAlreadyOpen = "SESSION_ALREADY_OPEN";

    /// <summary>Error code <c>OPEN_SALES_PENDING</c> (open sales pending); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string OpenSalesPending = "OPEN_SALES_PENDING";

    /// <summary>Error code <c>PENDING_PAYMENTS</c> (pending payments); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string PendingPayments = "PENDING_PAYMENTS";

    /// <summary>Error code <c>SESSION_NOT_CLOSING</c> (session not closing); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SessionNotClosing = "SESSION_NOT_CLOSING";

    /// <summary>Error code <c>NOT_DECLARED</c> (not declared); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string NotDeclared = "NOT_DECLARED";

    /// <summary>Error code <c>INSUFFICIENT_CASH</c> (insufficient cash); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string InsufficientCash = "INSUFFICIENT_CASH";

    /// <summary>Error code <c>SESSION_NOT_OPEN</c> (session not open); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SessionNotOpen = "SESSION_NOT_OPEN";

    /// <summary>Error code <c>SESSION_ALREADY_RELEASED</c> (the session has no cashier already); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SessionAlreadyReleased = "SESSION_ALREADY_RELEASED";

    /// <summary>Error code <c>SESSION_NOT_RELEASED</c> (the session still has a cashier: it cannot be taken); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SessionNotReleased = "SESSION_NOT_RELEASED";

    /// <summary>Error code <c>CUSTOMER_DUPLICATE</c> (customer duplicate); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CustomerDuplicate = "CUSTOMER_DUPLICATE";

    /// <summary>Error code <c>SYSTEM_CUSTOMER_IMMUTABLE</c> (system customer immutable); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SystemCustomerImmutable = "SYSTEM_CUSTOMER_IMMUTABLE";

    /// <summary>Error code <c>TAX_PROFILE_IN_USE</c> (tax profile in use); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string TaxProfileInUse = "TAX_PROFILE_IN_USE";

    /// <summary>Error code <c>DEFAULT_PROFILE_REQUIRED</c> (default profile required); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string DefaultProfileRequired = "DEFAULT_PROFILE_REQUIRED";

    /// <summary>Error code <c>BACKUP_IN_PROGRESS</c> (backup in progress); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BackupInProgress = "BACKUP_IN_PROGRESS";

    /// <summary>Error code <c>BACKUP_NEWER_THAN_CORE</c> (backup newer than core); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BackupNewerThanCore = "BACKUP_NEWER_THAN_CORE";

    /// <summary>Error code <c>IDEMPOTENCY_CONFLICT</c> (idempotency conflict); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string IdempotencyConflict = "IDEMPOTENCY_CONFLICT";

    /// <summary>Error code <c>RECEIPT_TOKEN_EXPIRED</c> (receipt token expired); maps to <see cref="ErrorType.Gone"/>.</summary>
    public const string ReceiptTokenExpired = "RECEIPT_TOKEN_EXPIRED";

    /// <summary>Error code <c>VERSION_MISMATCH</c> (version mismatch); maps to <see cref="ErrorType.PreconditionFailed"/>.</summary>
    public const string VersionMismatch = "VERSION_MISMATCH";

    /// <summary>Error code <c>FILE_TOO_LARGE</c> (file too large); maps to <see cref="ErrorType.PayloadTooLarge"/>.</summary>
    public const string FileTooLarge = "FILE_TOO_LARGE";

    /// <summary>Error code <c>INVALID_TAX_ID</c> (invalid tax id); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string InvalidTaxId = "INVALID_TAX_ID";

    /// <summary>Error code <c>LOGO_TOO_LARGE</c> (logo too large); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string LogoTooLarge = "LOGO_TOO_LARGE";

    /// <summary>Error code <c>LOGO_INVALID_TYPE</c> (logo invalid type); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string LogoInvalidType = "LOGO_INVALID_TYPE";

    /// <summary>Error code <c>RATE_PERIOD_OVERLAP</c> (rate period overlap); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string RatePeriodOverlap = "RATE_PERIOD_OVERLAP";

    /// <summary>Error code <c>BARCODE_CHECKSUM_INVALID</c> (barcode checksum invalid); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string BarcodeChecksumInvalid = "BARCODE_CHECKSUM_INVALID";

    /// <summary>Error code <c>ZERO_PRICE_NOT_ALLOWED</c> (zero price not allowed); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ZeroPriceNotAllowed = "ZERO_PRICE_NOT_ALLOWED";

    /// <summary>Error code <c>CATEGORY_DEPTH_EXCEEDED</c> (category depth exceeded); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string CategoryDepthExceeded = "CATEGORY_DEPTH_EXCEEDED";

    /// <summary>Error code <c>INVALID_ENCODING</c> (invalid encoding); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string InvalidEncoding = "INVALID_ENCODING";

    /// <summary>Error code <c>MISSING_HEADER</c> (missing header); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string MissingHeader = "MISSING_HEADER";

    /// <summary>Error code <c>REASON_REQUIRED</c> (reason required); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ReasonRequired = "REASON_REQUIRED";

    /// <summary>Error code <c>NOT_TRACKED</c> (not tracked); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string NotTracked = "NOT_TRACKED";

    /// <summary>Error code <c>INVALID_QUANTITY</c> (invalid quantity); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string InvalidQuantity = "INVALID_QUANTITY";

    /// <summary>Error code <c>VARIANT_INACTIVE</c> (variant inactive); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string VariantInactive = "VARIANT_INACTIVE";

    /// <summary>Error code <c>LINE_LIMIT_EXCEEDED</c> (line limit exceeded); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string LineLimitExceeded = "LINE_LIMIT_EXCEEDED";

    /// <summary>Error code <c>DISCOUNT_EXCEEDS_AMOUNT</c> (discount exceeds amount); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string DiscountExceedsAmount = "DISCOUNT_EXCEEDS_AMOUNT";

    /// <summary>Error code <c>DISCOUNT_REASON_REQUIRED</c> (discount reason required); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string DiscountReasonRequired = "DISCOUNT_REASON_REQUIRED";

    /// <summary>Error code <c>PRODUCT_NOT_DISCOUNTABLE</c> (product not discountable); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ProductNotDiscountable = "PRODUCT_NOT_DISCOUNTABLE";

    /// <summary>Error code <c>VOID_REASON_REQUIRED</c> (void reason required); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string VoidReasonRequired = "VOID_REASON_REQUIRED";

    /// <summary>Error code <c>PAYMENT_INSUFFICIENT</c> (payment insufficient); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string PaymentInsufficient = "PAYMENT_INSUFFICIENT";

    /// <summary>Error code <c>NON_CASH_OVERPAYMENT</c> (non cash overpayment); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string NonCashOverpayment = "NON_CASH_OVERPAYMENT";

    /// <summary>Error code <c>REFERENCE_REQUIRED</c> (reference required); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ReferenceRequired = "REFERENCE_REQUIRED";

    /// <summary>Error code <c>TOO_MANY_PAYMENTS</c> (too many payments); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TooManyPayments = "TOO_MANY_PAYMENTS";

    /// <summary>Error code <c>EMPTY_SALE</c> (empty sale); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string EmptySale = "EMPTY_SALE";

    /// <summary>Error code <c>TENDERED_LESS_THAN_AMOUNT</c> (tendered less than amount); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TenderedLessThanAmount = "TENDERED_LESS_THAN_AMOUNT";

    /// <summary>Error code <c>SENSITIVE_DATA_REJECTED</c> (sensitive data rejected); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string SensitiveDataRejected = "SENSITIVE_DATA_REJECTED";

    /// <summary>Error code <c>BREAKDOWN_MISMATCH</c> (breakdown mismatch); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string BreakdownMismatch = "BREAKDOWN_MISMATCH";

    /// <summary>Error code <c>OPENING_NOTE_REQUIRED</c> (opening note required); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string OpeningNoteRequired = "OPENING_NOTE_REQUIRED";

    /// <summary>Error code <c>DATE_RANGE_TOO_LARGE</c> (date range too large); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string DateRangeTooLarge = "DATE_RANGE_TOO_LARGE";

    /// <summary>Error code <c>INVALID_DOCUMENT</c> (invalid document); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string InvalidDocument = "INVALID_DOCUMENT";

    /// <summary>Error code <c>TEMPLATE_INVALID</c> (template invalid); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TemplateInvalid = "TEMPLATE_INVALID";

    /// <summary>Error code <c>TOO_MANY_DIMENSIONS</c> (too many dimensions); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TooManyDimensions = "TOO_MANY_DIMENSIONS";

    /// <summary>Error code <c>EXPORT_EXPIRED</c> (the export file expired after 24 hours); maps to <see cref="ErrorType.Gone"/>.</summary>
    public const string ExportExpired = "EXPORT_EXPIRED";

    /// <summary>Error code <c>EXPORT_NOT_READY</c> (the export job has not produced its file); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string ExportNotReady = "EXPORT_NOT_READY";

    /// <summary>Error code <c>INVALID_METRIC</c> (invalid metric); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string InvalidMetric = "INVALID_METRIC";

    /// <summary>Error code <c>BACKUP_CHECKSUM_MISMATCH</c> (backup checksum mismatch); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string BackupChecksumMismatch = "BACKUP_CHECKSUM_MISMATCH";

    /// <summary>Error code <c>DECRYPTION_FAILED</c> (decryption failed); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string DecryptionFailed = "DECRYPTION_FAILED";

    /// <summary>Error code <c>PASSWORD_TOO_SHORT</c> (password too short); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string PasswordTooShort = "PASSWORD_TOO_SHORT";

    /// <summary>Error code <c>PASSWORD_COMPROMISED</c> (password compromised); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string PasswordCompromised = "PASSWORD_COMPROMISED";

    /// <summary>Error code <c>PASSWORD_CONTAINS_USERNAME</c> (password contains username); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string PasswordContainsUsername = "PASSWORD_CONTAINS_USERNAME";

    /// <summary>Error code <c>SETUP_REQUIRED</c> (setup required); maps to <see cref="ErrorType.Locked"/>.</summary>
    public const string SetupRequired = "SETUP_REQUIRED";

    /// <summary>Error code <c>ACCOUNT_LOCKED</c> (account locked); maps to <see cref="ErrorType.Locked"/>.</summary>
    public const string AccountLocked = "ACCOUNT_LOCKED";

    /// <summary>Error code <c>PRECONDITION_REQUIRED</c> (precondition required); maps to <see cref="ErrorType.PreconditionRequired"/>.</summary>
    public const string PreconditionRequired = "PRECONDITION_REQUIRED";

    /// <summary>Error code <c>RATE_LIMITED</c> (rate limited); maps to <see cref="ErrorType.TooManyRequests"/>.</summary>
    public const string RateLimited = "RATE_LIMITED";

    /// <summary>Error code <c>PIN_LOCKED_ON_TERMINAL</c> (pin locked on terminal); maps to <see cref="ErrorType.TooManyRequests"/>.</summary>
    public const string PinLockedOnTerminal = "PIN_LOCKED_ON_TERMINAL";

    /// <summary>Error code <c>PROVIDER_UNAVAILABLE</c> (provider unavailable); maps to <see cref="ErrorType.Unavailable"/>.</summary>
    public const string ProviderUnavailable = "PROVIDER_UNAVAILABLE";

    /// <summary>Error code <c>PLUGIN_HOOK_TIMEOUT</c> (plugin hook timeout); maps to <see cref="ErrorType.GatewayTimeout"/>.</summary>
    public const string PluginHookTimeout = "PLUGIN_HOOK_TIMEOUT";

    /// <summary>Error code <c>BACKUP_NOT_CONFIGURED</c> (backups need <c>Backups:EncryptionKey</c>); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BackupNotConfigured = "BACKUP_NOT_CONFIGURED";

    /// <summary>Error code <c>BACKUP_INCOMPATIBLE</c> (the backup does not fit the current database structure); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string BackupIncompatible = "BACKUP_INCOMPATIBLE";

    /// <summary>Error code <c>PASSWORD_RESET_REQUIRED</c> (the account came from a data import and has no usable password until an administrator resets it); maps to <see cref="ErrorType.Unauthorized"/>.</summary>
    public const string PasswordResetRequired = "PASSWORD_RESET_REQUIRED";

    /// <summary>Error code <c>IMPORT_TARGET_NOT_FRESH</c> (<c>pos import-full</c> only loads into a fresh installation); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string ImportTargetNotFresh = "IMPORT_TARGET_NOT_FRESH";

    /// <summary>Error code <c>MAINTENANCE_MODE</c> (a restore is running); maps to <see cref="ErrorType.Unavailable"/>.</summary>
    public const string MaintenanceMode = "MAINTENANCE_MODE";

    /// <summary>Error code <c>BRANCH_CODE_TAKEN</c> (the branch code is already used); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BranchCodeTaken = "BRANCH_CODE_TAKEN";

    /// <summary>Error code <c>REGISTER_CODE_TAKEN</c> (the register code is already used in the branch); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string RegisterCodeTaken = "REGISTER_CODE_TAKEN";

    /// <summary>Error code <c>TICKET_PREFIX_TAKEN</c> (the ticket prefix is already used by another register); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string TicketPrefixTaken = "TICKET_PREFIX_TAKEN";

    /// <summary>Error code <c>BRANCH_IS_MAIN</c> (the main branch cannot be deactivated); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BranchIsMain = "BRANCH_IS_MAIN";

    /// <summary>Error code <c>BRANCH_HAS_ACTIVE_REGISTERS</c> (the branch still has active registers); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BranchHasActiveRegisters = "BRANCH_HAS_ACTIVE_REGISTERS";

    /// <summary>Error code <c>BRANCH_INACTIVE</c> (the branch is inactive); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string BranchInactive = "BRANCH_INACTIVE";

    /// <summary>Error code <c>REGISTER_INACTIVE</c> (the register is inactive); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string RegisterInactive = "REGISTER_INACTIVE";

    /// <summary>Error code <c>REGISTER_HAS_OPEN_SESSION</c> (the register has an OPEN or CLOSING cash session); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string RegisterHasOpenSession = "REGISTER_HAS_OPEN_SESSION";

    /// <summary>Error code <c>TICKET_NUMBER_DECREASE</c> (the next ticket number can only increase); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TicketNumberDecrease = "TICKET_NUMBER_DECREASE";

    /// <summary>Error code <c>COUNT_ALREADY_OPEN</c> (the branch already has a physical count in progress); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CountAlreadyOpen = "COUNT_ALREADY_OPEN";

    /// <summary>Error code <c>COUNT_NOT_EDITABLE</c> (the count status does not allow the action); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CountNotEditable = "COUNT_NOT_EDITABLE";

    /// <summary>Error code <c>COUNT_APPROVAL_REQUIRED</c> (the count is worth more than the approval threshold); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string CountApprovalRequired = "COUNT_APPROVAL_REQUIRED";

    /// <summary>Error code <c>TRANSFER_SAME_BRANCH</c> (origin and destination are the same branch); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TransferSameBranch = "TRANSFER_SAME_BRANCH";

    /// <summary>Error code <c>TRANSFER_OVER_RECEIPT</c> (a line received more than was sent); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TransferOverReceipt = "TRANSFER_OVER_RECEIPT";

    /// <summary>Error code <c>TRANSFER_NOT_EDITABLE</c> (the transfer status does not allow the action); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string TransferNotEditable = "TRANSFER_NOT_EDITABLE";

    /// <summary>Error code <c>PARKED_LIMIT_EXCEEDED</c> (the register already holds the maximum of parked sales); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ParkedLimitExceeded = "PARKED_LIMIT_EXCEEDED";

    /// <summary>Error code <c>SALE_REGISTER_MISMATCH</c> (a parked sale can only be resumed from its own register); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SaleRegisterMismatch = "SALE_REGISTER_MISMATCH";

    /// <summary>Error code <c>SPLIT_INCOMPLETE</c> (the parts of a split do not assign every line quantity exactly); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string SplitIncomplete = "SPLIT_INCOMPLETE";

    /// <summary>Error code <c>SUPPLIER_DUPLICATE</c> (the tax id or the code of the supplier is already used); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SupplierDuplicate = "SUPPLIER_DUPLICATE";

    /// <summary>Error code <c>SUPPLIER_IN_USE</c> (the supplier has purchase orders or receipts and cannot be deleted); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SupplierInUse = "SUPPLIER_IN_USE";

    /// <summary>Error code <c>SUPPLIER_INACTIVE</c> (the supplier is inactive and takes no new orders or receipts); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SupplierInactive = "SUPPLIER_INACTIVE";

    /// <summary>Error code <c>PO_NOT_EDITABLE</c> (the purchase order status does not allow the action); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string PoNotEditable = "PO_NOT_EDITABLE";

    /// <summary>Error code <c>PO_NOT_RECEIVABLE</c> (the purchase order is not approved or partially received); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string PoNotReceivable = "PO_NOT_RECEIVABLE";

    /// <summary>Error code <c>OVER_RECEIPT_NOT_ALLOWED</c> (the receipt exceeds what is pending on the purchase order and needs over-receive authorization); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string OverReceiptNotAllowed = "OVER_RECEIPT_NOT_ALLOWED";

    /// <summary>Error code <c>RECEIPT_NOT_EDITABLE</c> (the goods receipt status does not allow the action); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string ReceiptNotEditable = "RECEIPT_NOT_EDITABLE";

    /// <summary>Error code <c>OPTIONS_LOCKED</c> (the number and order of the option axes cannot change once defined); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string OptionsLocked = "OPTIONS_LOCKED";

    /// <summary>Error code <c>OPTION_VALUE_IN_USE</c> (an option value is used by a variant); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string OptionValueInUse = "OPTION_VALUE_IN_USE";

    /// <summary>Error code <c>VARIANT_COMBINATION_TAKEN</c> (another variant already has the combination of option values); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string VariantCombinationTaken = "VARIANT_COMBINATION_TAKEN";

    /// <summary>Error code <c>VARIANT_IS_DEFAULT</c> (the default variant cannot be archived); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string VariantIsDefault = "VARIANT_IS_DEFAULT";

    /// <summary>Error code <c>LAST_ACTIVE_VARIANT</c> (the last active variant cannot be archived); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string LastActiveVariant = "LAST_ACTIVE_VARIANT";

    /// <summary>Error code <c>PRODUCT_HAS_NO_OPTIONS</c> (the product has no options); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ProductHasNoOptions = "PRODUCT_HAS_NO_OPTIONS";

    /// <summary>Error code <c>VARIANT_LIMIT_EXCEEDED</c> (the product reached the variant limit); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string VariantLimitExceeded = "VARIANT_LIMIT_EXCEEDED";

    /// <summary>Error code <c>MODIFIERS_INVALID</c> (the chosen modifiers do not satisfy the groups of the product); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ModifiersInvalid = "MODIFIERS_INVALID";

    /// <summary>Error code <c>LINE_IS_MODIFIER</c> (a modifier sub-line cannot be edited, deleted or discounted directly); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string LineIsModifier = "LINE_IS_MODIFIER";

    /// <summary>Error code <c>MODIFIER_GROUP_INACTIVE</c> (an archived modifier group cannot be assigned); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string ModifierGroupInactive = "MODIFIER_GROUP_INACTIVE";

    /// <summary>Error code <c>MODIFIER_CONSUMPTION_INVALID</c> (the consumed variant does not track stock or has modifiers); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ModifierConsumptionInvalid = "MODIFIER_CONSUMPTION_INVALID";

    /// <summary>Error code <c>CREDIT_NOT_ALLOWED</c> (the customer has no credit account enabled, or cannot have one); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CreditNotAllowed = "CREDIT_NOT_ALLOWED";

    /// <summary>Error code <c>CREDIT_BALANCE_OUTSTANDING</c> (the customer still has a credit balance, so it cannot be anonymized); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CreditBalanceOutstanding = "CREDIT_BALANCE_OUTSTANDING";

    /// <summary>Error code <c>CREDIT_LIMIT_EXCEEDED</c> (the charge would exceed the credit limit of the customer); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string CreditLimitExceeded = "CREDIT_LIMIT_EXCEEDED";

    /// <summary>Error code <c>CUSTOMER_REQUIRED</c> (the operation needs a customer other than Consumidor final); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string CustomerRequired = "CUSTOMER_REQUIRED";

    /// <summary>Error code <c>CREDIT_OVERPAYMENT</c> (the payment exceeds the balance owed); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string CreditOverpayment = "CREDIT_OVERPAYMENT";

    /// <summary>Error code <c>DEPOSIT_TOO_LOW</c> (the first payment of a layaway is below the minimum deposit); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string DepositTooLow = "DEPOSIT_TOO_LOW";

    /// <summary>Error code <c>METHOD_NOT_ALLOWED</c> (the payment method cannot be used for this operation, e.g. STORE_CREDIT on a layaway); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";

    /// <summary>Error code <c>LAYAWAY_DISCOUNT_NOT_ALLOWED</c> (a layaway cannot start with a loyalty or coupon discount); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string LayawayDiscountNotAllowed = "LAYAWAY_DISCOUNT_NOT_ALLOWED";

    /// <summary>Error code <c>SALE_NOT_PARTIALLY_PAID</c> (the operation needs a layaway sale in PARTIALLY_PAID); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string SaleNotPartiallyPaid = "SALE_NOT_PARTIALLY_PAID";

    /// <summary>Error code <c>INSUFFICIENT_POINTS</c> (the customer does not have the loyalty points to redeem, or fewer than the minimum); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string InsufficientPoints = "INSUFFICIENT_POINTS";

    /// <summary>Error code <c>COUPON_INVALID</c> (the coupon cannot be used on the sale; the <c>reason</c> extension says why); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string CouponInvalid = "COUPON_INVALID";

    /// <summary>Error code <c>DOCUMENT_DISCOUNT_TAKEN</c> (the sale already has a document discount of another source); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string DocumentDiscountTaken = "DOCUMENT_DISCOUNT_TAKEN";

    /// <summary>Error code <c>LOYALTY_DISABLED</c> (the loyalty program is not enabled); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string LoyaltyDisabled = "LOYALTY_DISABLED";

    /// <summary>Error code <c>WEBHOOK_URL_INVALID</c> (the URL of the webhook is not allowed: scheme, credentials or a blocked address); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string WebhookUrlInvalid = "WEBHOOK_URL_INVALID";

    /// <summary>Error code <c>UNKNOWN_EVENT_TYPE</c> (the event type is not in the catalog); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string UnknownEventType = "UNKNOWN_EVENT_TYPE";

    /// <summary>Error code <c>WEBHOOK_NOT_ACTIVE</c> (the webhook is disabled or suspended); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string WebhookNotActive = "WEBHOOK_NOT_ACTIVE";

    /// <summary>Error code <c>DELIVERY_IN_PROGRESS</c> (another delivery of the same event to the webhook is still pending); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string DeliveryInProgress = "DELIVERY_IN_PROGRESS";

    /// <summary>Error code <c>SECRETS_KEY_NOT_CONFIGURED</c> (<c>Integrations:SecretsKey</c> is missing or invalid); maps to <see cref="ErrorType.Unavailable"/>.</summary>
    public const string SecretsKeyNotConfigured = "SECRETS_KEY_NOT_CONFIGURED";

    /// <summary>Error code <c>TICKET_BLOCK_LIMIT</c> (the terminal already holds two ticket blocks it has not used up); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string TicketBlockLimit = "TICKET_BLOCK_LIMIT";

    /// <summary>Error code <c>SYNC_SIGNING_KEY_NOT_CONFIGURED</c> (<c>Sync:BundleSigningKey</c> is missing or invalid); maps to <see cref="ErrorType.Unavailable"/>.</summary>
    public const string SyncSigningKeyNotConfigured = "SYNC_SIGNING_KEY_NOT_CONFIGURED";

    /// <summary>Error code <c>TERMINAL_MISMATCH</c> (the terminal of the request body is not the terminal of the device token); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string TerminalMismatch = "TERMINAL_MISMATCH";

    /// <summary>Error code <c>UNKNOWN_OPERATION</c> (a sync operation of a type the server does not know); reported in the result of the operation, maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string UnknownOperation = "UNKNOWN_OPERATION";

    /// <summary>Error code <c>SALE_INVALID</c> (the document of an offline sale is not coherent); reported in the result of the operation, maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string SaleInvalid = "SALE_INVALID";

    /// <summary>Error code <c>TICKET_NUMBER_INVALID</c> (the ticket number of an offline sale is not in a block of the terminal or is already used); reported in the result of the operation, maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string TicketNumberInvalid = "TICKET_NUMBER_INVALID";

    /// <summary>Error code <c>CASH_SESSION_INVALID</c> (the cash session of an offline operation does not exist or belongs to another register); reported in the result of the operation, maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string CashSessionInvalid = "CASH_SESSION_INVALID";

    /// <summary>Error code <c>CUSTOMER_INVALID</c> (the customer created offline breaks the rules of CLI-01); reported in the result of the operation, maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string CustomerInvalid = "CUSTOMER_INVALID";

    /// <summary>Error code <c>OPERATION_FAILED</c> (an unexpected failure while applying a sync operation; it was rolled back); reported in the result of the operation, maps to <see cref="ErrorType.Failure"/>.</summary>
    public const string OperationFailed = "OPERATION_FAILED";

    /// <summary>Error code <c>OP_ID_CONFLICT</c> (the op_id of a sync operation was already used by another terminal); reported in the result of the operation, maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string OpIdConflict = "OP_ID_CONFLICT";

    /// <summary>Error code <c>SYNC_BUSY</c> (the server has no free slot to process the push now, or the lock of the terminal is held by another push; retry after the <c>Retry-After</c> seconds); maps to <see cref="ErrorType.Unavailable"/>.</summary>
    public const string SyncBusy = "SYNC_BUSY";

    /// <summary>Error code <c>RESOLUTION_NOT_ALLOWED</c> (the resolution is not allowed for the kind of the sync conflict); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string ResolutionNotAllowed = "RESOLUTION_NOT_ALLOWED";

    /// <summary>Error code <c>CONFLICT_ALREADY_RESOLVED</c> (the sync conflict was already resolved); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string ConflictAlreadyResolved = "CONFLICT_ALREADY_RESOLVED";

    /// <summary>Error code <c>MERGE_NOT_ALLOWED</c> (the duplicate customer has store-credit entries or loyalty points, or the target cannot receive the merge); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string MergeNotAllowed = "MERGE_NOT_ALLOWED";

    /// <summary>Error code <c>PHONE_TAKEN</c> (the phone of the customer created offline now belongs to another customer); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string PhoneTaken = "PHONE_TAKEN";

    /// <summary>Error code <c>PLUGIN_SIGNATURE_INVALID</c> (the signature of the manifest does not verify with any trusted key of the source); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string PluginSignatureInvalid = "PLUGIN_SIGNATURE_INVALID";

    /// <summary>Error code <c>PLUGIN_SETTINGS_INVALID</c> (the settings do not satisfy the settings schema of the plugin; <c>errors[]</c> lists them by path); maps to <see cref="ErrorType.Validation"/>.</summary>
    public const string PluginSettingsInvalid = "PLUGIN_SETTINGS_INVALID";

    /// <summary>Error code <c>PLUGIN_INCOMPATIBLE</c> (the plugin does not support the running core version); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string PluginIncompatible = "PLUGIN_INCOMPATIBLE";

    /// <summary>Error code <c>PLUGIN_ALREADY_INSTALLED</c> (the plugin is already installed); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string PluginAlreadyInstalled = "PLUGIN_ALREADY_INSTALLED";

    /// <summary>Error code <c>PLUGIN_OWNED</c> (the webhook belongs to a plugin and is managed through it); maps to <see cref="ErrorType.Conflict"/>.</summary>
    public const string PluginOwned = "PLUGIN_OWNED";

    /// <summary>Error code <c>PLUGIN_PERMISSION_DENIED</c> (the plugin asks for a permission that does not exist or that would let it escalate); maps to <see cref="ErrorType.Forbidden"/>.</summary>
    public const string PluginPermissionDenied = "PLUGIN_PERMISSION_DENIED";

    /// <summary>Error code <c>INTERNAL_ERROR</c> (internal error); maps to <see cref="ErrorType.Failure"/>.</summary>
    public const string InternalError = "INTERNAL_ERROR";

    private static readonly Dictionary<string, ErrorType> Map = new(StringComparer.Ordinal)
    {
        [PairingCodeInvalid] = ErrorType.BadRequest,
        [ValidationFailed] = ErrorType.BadRequest,
        [Unauthenticated] = ErrorType.Unauthorized,
        [InvalidCredentials] = ErrorType.Unauthorized,
        [PinNotAllowedOnDevice] = ErrorType.Unauthorized,
        [TokenStale] = ErrorType.Unauthorized,
        [RefreshReused] = ErrorType.Unauthorized,
        [OverrideInvalid] = ErrorType.Unauthorized,
        [ApiKeyInvalid] = ErrorType.Unauthorized,
        [ApiKeyRevoked] = ErrorType.Unauthorized,
        [PasswordResetRequired] = ErrorType.Unauthorized,
        [Forbidden] = ErrorType.Forbidden,
        [LimitExceeded] = ErrorType.Forbidden,
        [DiscountLimitExceeded] = ErrorType.Forbidden,
        [VoidAmountAboveLimit] = ErrorType.Forbidden,
        [SessionClosed] = ErrorType.Forbidden,
        [AdjustmentApprovalRequired] = ErrorType.Forbidden,
        [DifferenceApprovalRequired] = ErrorType.Forbidden,
        [CashMovementApprovalRequired] = ErrorType.Forbidden,
        [NotFound] = ErrorType.NotFound,
        [CodeNotFound] = ErrorType.NotFound,
        [PrinterNotFound] = ErrorType.NotFound,
        [SetupAlreadyCompleted] = ErrorType.Conflict,
        [CurrencyLocked] = ErrorType.Conflict,
        [LastAdmin] = ErrorType.Conflict,
        [SystemRoleImmutable] = ErrorType.Conflict,
        [UsernameTaken] = ErrorType.Conflict,
        [SkuTaken] = ErrorType.Conflict,
        [BarcodeTaken] = ErrorType.Conflict,
        [CategoryNotEmpty] = ErrorType.Conflict,
        [CodeAmbiguous] = ErrorType.Conflict,
        [JobAlreadyApplied] = ErrorType.Conflict,
        [JobNotValidated] = ErrorType.Conflict,
        [InvalidState] = ErrorType.Conflict,
        [CodeTaken] = ErrorType.Conflict,
        [InsufficientStock] = ErrorType.Conflict,
        [InitialStockNotAllowed] = ErrorType.Conflict,
        [NoOpenCashSession] = ErrorType.Conflict,
        [SaleNotEditable] = ErrorType.Conflict,
        [SaleNotVoidable] = ErrorType.Conflict,
        [CashSessionClosed] = ErrorType.Conflict,
        [SessionAlreadyOpen] = ErrorType.Conflict,
        [OpenSalesPending] = ErrorType.Conflict,
        [PendingPayments] = ErrorType.Conflict,
        [SessionNotClosing] = ErrorType.Conflict,
        [NotDeclared] = ErrorType.Conflict,
        [InsufficientCash] = ErrorType.Conflict,
        [SessionNotOpen] = ErrorType.Conflict,
        [SessionAlreadyReleased] = ErrorType.Conflict,
        [SessionNotReleased] = ErrorType.Conflict,
        [CustomerDuplicate] = ErrorType.Conflict,
        [SystemCustomerImmutable] = ErrorType.Conflict,
        [TaxProfileInUse] = ErrorType.Conflict,
        [DefaultProfileRequired] = ErrorType.Conflict,
        [BackupInProgress] = ErrorType.Conflict,
        [BackupNewerThanCore] = ErrorType.Conflict,
        [BackupNotConfigured] = ErrorType.Conflict,
        [ImportTargetNotFresh] = ErrorType.Conflict,
        [IdempotencyConflict] = ErrorType.Conflict,
        [ReceiptTokenExpired] = ErrorType.Gone,
        [ExportExpired] = ErrorType.Gone,
        [ExportNotReady] = ErrorType.Conflict,
        [VersionMismatch] = ErrorType.PreconditionFailed,
        [FileTooLarge] = ErrorType.PayloadTooLarge,
        [InvalidTaxId] = ErrorType.Validation,
        [LogoTooLarge] = ErrorType.Validation,
        [LogoInvalidType] = ErrorType.Validation,
        [RatePeriodOverlap] = ErrorType.Validation,
        [BarcodeChecksumInvalid] = ErrorType.Validation,
        [ZeroPriceNotAllowed] = ErrorType.Validation,
        [CategoryDepthExceeded] = ErrorType.Validation,
        [InvalidEncoding] = ErrorType.Validation,
        [MissingHeader] = ErrorType.Validation,
        [ReasonRequired] = ErrorType.Validation,
        [NotTracked] = ErrorType.Validation,
        [InvalidQuantity] = ErrorType.Validation,
        [VariantInactive] = ErrorType.Validation,
        [LineLimitExceeded] = ErrorType.Validation,
        [DiscountExceedsAmount] = ErrorType.Validation,
        [DiscountReasonRequired] = ErrorType.Validation,
        [ProductNotDiscountable] = ErrorType.Validation,
        [VoidReasonRequired] = ErrorType.Validation,
        [PaymentInsufficient] = ErrorType.Validation,
        [NonCashOverpayment] = ErrorType.Validation,
        [ReferenceRequired] = ErrorType.Validation,
        [TooManyPayments] = ErrorType.Validation,
        [EmptySale] = ErrorType.Validation,
        [TenderedLessThanAmount] = ErrorType.Validation,
        [SensitiveDataRejected] = ErrorType.Validation,
        [BreakdownMismatch] = ErrorType.Validation,
        [OpeningNoteRequired] = ErrorType.Validation,
        [DateRangeTooLarge] = ErrorType.Validation,
        [InvalidDocument] = ErrorType.Validation,
        [TemplateInvalid] = ErrorType.Validation,
        [TooManyDimensions] = ErrorType.Validation,
        [InvalidMetric] = ErrorType.Validation,
        [BackupChecksumMismatch] = ErrorType.Validation,
        [DecryptionFailed] = ErrorType.Validation,
        [BackupIncompatible] = ErrorType.Validation,
        [PasswordTooShort] = ErrorType.Validation,
        [PasswordCompromised] = ErrorType.Validation,
        [PasswordContainsUsername] = ErrorType.Validation,
        [SetupRequired] = ErrorType.Locked,
        [AccountLocked] = ErrorType.Locked,
        [PreconditionRequired] = ErrorType.PreconditionRequired,
        [RateLimited] = ErrorType.TooManyRequests,
        [PinLockedOnTerminal] = ErrorType.TooManyRequests,
        [ProviderUnavailable] = ErrorType.Unavailable,
        [MaintenanceMode] = ErrorType.Unavailable,
        [PluginHookTimeout] = ErrorType.GatewayTimeout,
        [BranchCodeTaken] = ErrorType.Conflict,
        [RegisterCodeTaken] = ErrorType.Conflict,
        [TicketPrefixTaken] = ErrorType.Conflict,
        [BranchIsMain] = ErrorType.Conflict,
        [BranchHasActiveRegisters] = ErrorType.Conflict,
        [BranchInactive] = ErrorType.Conflict,
        [RegisterInactive] = ErrorType.Conflict,
        [RegisterHasOpenSession] = ErrorType.Conflict,
        [TicketNumberDecrease] = ErrorType.Validation,
        [CountAlreadyOpen] = ErrorType.Conflict,
        [CountNotEditable] = ErrorType.Conflict,
        [CountApprovalRequired] = ErrorType.Forbidden,
        [TransferSameBranch] = ErrorType.Validation,
        [TransferOverReceipt] = ErrorType.Validation,
        [TransferNotEditable] = ErrorType.Conflict,
        [ParkedLimitExceeded] = ErrorType.Validation,
        [SaleRegisterMismatch] = ErrorType.Conflict,
        [SplitIncomplete] = ErrorType.Validation,
        [SupplierDuplicate] = ErrorType.Conflict,
        [SupplierInUse] = ErrorType.Conflict,
        [SupplierInactive] = ErrorType.Conflict,
        [PoNotEditable] = ErrorType.Conflict,
        [PoNotReceivable] = ErrorType.Conflict,
        [OverReceiptNotAllowed] = ErrorType.Forbidden,
        [ReceiptNotEditable] = ErrorType.Conflict,
        [OptionsLocked] = ErrorType.Conflict,
        [OptionValueInUse] = ErrorType.Conflict,
        [VariantCombinationTaken] = ErrorType.Conflict,
        [VariantIsDefault] = ErrorType.Conflict,
        [LastActiveVariant] = ErrorType.Conflict,
        [ProductHasNoOptions] = ErrorType.Validation,
        [VariantLimitExceeded] = ErrorType.Validation,
        [ModifiersInvalid] = ErrorType.Validation,
        [LineIsModifier] = ErrorType.Validation,
        [ModifierGroupInactive] = ErrorType.Conflict,
        [ModifierConsumptionInvalid] = ErrorType.Validation,
        [CreditNotAllowed] = ErrorType.Conflict,
        [CreditBalanceOutstanding] = ErrorType.Conflict,
        [CreditLimitExceeded] = ErrorType.Conflict,
        [CustomerRequired] = ErrorType.Validation,
        [CreditOverpayment] = ErrorType.Validation,
        [InsufficientPoints] = ErrorType.Validation,
        [CouponInvalid] = ErrorType.Validation,
        [DocumentDiscountTaken] = ErrorType.Conflict,
        [LoyaltyDisabled] = ErrorType.Conflict,
        [DepositTooLow] = ErrorType.Validation,
        [MethodNotAllowed] = ErrorType.Validation,
        [LayawayDiscountNotAllowed] = ErrorType.Conflict,
        [SaleNotPartiallyPaid] = ErrorType.Conflict,
        [WebhookUrlInvalid] = ErrorType.Validation,
        [UnknownEventType] = ErrorType.Validation,
        [WebhookNotActive] = ErrorType.Conflict,
        [DeliveryInProgress] = ErrorType.Conflict,
        [SecretsKeyNotConfigured] = ErrorType.Unavailable,
        [TicketBlockLimit] = ErrorType.Conflict,
        [SyncSigningKeyNotConfigured] = ErrorType.Unavailable,
        [TerminalMismatch] = ErrorType.Forbidden,
        [UnknownOperation] = ErrorType.Validation,
        [SaleInvalid] = ErrorType.Validation,
        [TicketNumberInvalid] = ErrorType.Validation,
        [CashSessionInvalid] = ErrorType.Validation,
        [CustomerInvalid] = ErrorType.Validation,
        [OperationFailed] = ErrorType.Failure,
        [OpIdConflict] = ErrorType.Conflict,
        [SyncBusy] = ErrorType.Unavailable,
        [ResolutionNotAllowed] = ErrorType.Validation,
        [ConflictAlreadyResolved] = ErrorType.Conflict,
        [MergeNotAllowed] = ErrorType.Conflict,
        [PhoneTaken] = ErrorType.Conflict,
        [PluginSignatureInvalid] = ErrorType.Validation,
        [PluginSettingsInvalid] = ErrorType.Validation,
        [PluginIncompatible] = ErrorType.Conflict,
        [PluginAlreadyInstalled] = ErrorType.Conflict,
        [PluginOwned] = ErrorType.Conflict,
        [PluginPermissionDenied] = ErrorType.Forbidden,
        [InternalError] = ErrorType.Failure,
    };

    /// <summary>All known codes with their error type.</summary>
    public static IReadOnlyDictionary<string, ErrorType> All => Map;

    /// <summary>Returns the error type of a code, or <see cref="ErrorType.Failure"/> when the code is unknown.</summary>
    /// <param name="code">Error code to look up.</param>
    /// <returns>The error type mapped to the code.</returns>
    public static ErrorType TypeOf(string code) => Map.TryGetValue(code, out var type) ? type : ErrorType.Failure;

    /// <summary>Returns true when <paramref name="code"/> belongs to the catalog.</summary>
    /// <param name="code">Error code to look up.</param>
    /// <returns>True when the code is known.</returns>
    public static bool IsKnown(string code) => Map.ContainsKey(code);
}
