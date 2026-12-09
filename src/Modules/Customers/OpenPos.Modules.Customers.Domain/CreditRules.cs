// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>Pure rules of the customer credit accounts (CLI-04): the balance arithmetic, the credit limit and the payment ceiling.</summary>
public static class CreditRules
{
    /// <summary>The largest credit limit, so that the ledger columns (numeric(19,4)) never overflow.</summary>
    public const decimal MaxAmount = 999_999_999_999m;

    /// <summary>The longest reason, reference or note.</summary>
    public const int MaxTextLength = 500;

    /// <summary>The contribution of a line to the balance: charges and adjustments add, payments and reversals subtract (an adjustment keeps its sign).</summary>
    /// <param name="type">The kind of the line.</param>
    /// <param name="amount">The amount of the line: positive, except an adjustment that may be negative.</param>
    /// <returns>The signed contribution.</returns>
    public static decimal Signed(CreditEntryType type, decimal amount) =>
        type switch
        {
            CreditEntryType.Charge or CreditEntryType.Adjustment => amount,
            _ => -amount,
        };

    /// <summary>The balance of a ledger: the sum of <c>CHARGE + ADJUSTMENT - PAYMENT - REVERSAL</c>.</summary>
    /// <param name="entries">The lines.</param>
    /// <returns>What the customer owes.</returns>
    public static decimal Balance(IEnumerable<(CreditEntryType Type, decimal Amount)> entries) => entries.Sum(entry => Signed(entry.Type, entry.Amount));

    /// <summary>What can still be charged to an account.</summary>
    /// <param name="enabled">Whether credit is enabled.</param>
    /// <param name="limit">The credit limit.</param>
    /// <param name="balance">The balance.</param>
    /// <returns>The available credit; zero when it is not enabled or the balance already reaches the limit.</returns>
    public static decimal Available(bool enabled, decimal limit, decimal balance) => enabled ? Math.Max(limit - balance, 0m) : 0m;

    /// <summary>Whether an amount is a valid money value: at most 4 decimals and within the ledger range.</summary>
    /// <param name="amount">The amount.</param>
    /// <returns><c>true</c> when it fits.</returns>
    public static bool IsValidScale(decimal amount) => decimal.Round(amount, 4) == amount && Math.Abs(amount) <= MaxAmount;

    /// <summary>Checks that a sale can charge an amount to the account (CLI-04 RN-3).</summary>
    /// <param name="account">The account, read under the row lock.</param>
    /// <param name="amount">The amount of the STORE_CREDIT payment.</param>
    /// <returns>Success, CUSTOMER_REQUIRED (the system customer), CREDIT_NOT_ALLOWED (not enabled or anonymized) or CREDIT_LIMIT_EXCEEDED.</returns>
    public static Result CheckCharge(CreditAccount account, decimal amount)
    {
        if (account.IsSystem)
        {
            return CustomerErrors.CreditCustomerRequired();
        }

        if (account.IsAnonymized || account.IsArchived || !account.Enabled)
        {
            return CustomerErrors.CreditNotAllowed(account.IsAnonymized ? "An anonymized customer cannot buy on credit" : account.IsArchived ? "A merged (archived) customer cannot buy on credit" : "The customer does not have credit enabled");
        }

        return account.Balance + amount > account.Limit ? CustomerErrors.CreditLimitExceeded(account.Available, account.Limit, account.Balance) : Result.Success();
    }

    /// <summary>Checks that a payment does not exceed what the customer owes (CLI-04 RN-5).</summary>
    /// <param name="account">The account, read under the row lock.</param>
    /// <param name="amount">The amount of the payment.</param>
    /// <returns>Success, CREDIT_NOT_ALLOWED (system or anonymized customer) or CREDIT_OVERPAYMENT.</returns>
    public static Result CheckPayment(CreditAccount account, decimal amount)
    {
        if (account.IsSystem || account.IsAnonymized || account.IsArchived)
        {
            return CustomerErrors.CreditNotAllowed(account.IsSystem ? "The system customer has no credit account" : account.IsArchived ? "A merged (archived) customer has no credit account" : "An anonymized customer has no credit account");
        }

        return amount > account.Balance ? CustomerErrors.CreditOverpayment(account.Balance) : Result.Success();
    }

    /// <summary>Checks that an adjustment can be written for the account.</summary>
    /// <param name="account">The account.</param>
    /// <param name="amount">The signed amount.</param>
    /// <param name="reason">The reason.</param>
    /// <returns>Success, a validation error, or CREDIT_NOT_ALLOWED for the system or an anonymized customer.</returns>
    public static Result CheckAdjustment(CreditAccount account, decimal amount, string? reason)
    {
        if (account.IsSystem || account.IsAnonymized || account.IsArchived)
        {
            return CustomerErrors.CreditNotAllowed(account.IsSystem ? "The system customer has no credit account" : account.IsArchived ? "A merged (archived) customer has no credit account" : "An anonymized customer has no credit account");
        }

        if (amount == 0m || !IsValidScale(amount))
        {
            return Error.Validation("amount", "must be a non-zero amount with at most 4 decimals", "invalid");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Error.Validation("reason", "is required", "required");
        }

        return reason.Trim().Length > MaxTextLength ? CustomerErrors.FieldTooLong("reason", MaxTextLength) : Result.Success();
    }
}
