// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>The customer operations the resolution of a CUSTOMER_DUPLICATE conflict needs (OFF-03 RN-4). They run in the transaction that Sync opened.</summary>
public interface ICustomerMerge
{
    /// <summary>
    /// Merges the duplicate into the target: its sales go to the target and the duplicate is archived. The duplicate cannot have any store-credit entry or any loyalty-ledger entry
    /// ledger entry (MERGE_NOT_ALLOWED); it is locked <c>FOR UPDATE</c> first, so an offline sale in flight for it settles before its sales are moved; the target must be an existing, active, non-system customer (MERGE_NOT_ALLOWED), and not the duplicate itself.
    /// </summary>
    /// <param name="duplicateId">The customer created offline.</param>
    /// <param name="targetId">The customer that stays.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, NOT_FOUND when the duplicate does not exist, or MERGE_NOT_ALLOWED.</returns>
    Task<Result> MergeAsync(Guid duplicateId, Guid targetId, CancellationToken cancellationToken = default);

    /// <summary>Tells whether a customer still holds the phone or the e-mail of a conflict, to revalidate the default target of a merge.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="phoneE164">The phone in E.164, or <c>null</c>.</param>
    /// <param name="email">The e-mail, or <c>null</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the customer exists, is active and holds the phone or the e-mail.</returns>
    Task<bool> HoldsContactAsync(Guid customerId, string? phoneE164, string? email, CancellationToken cancellationToken = default);

    /// <summary>Gives the phone the terminal typed to the customer created offline, if nobody has it now.</summary>
    /// <param name="customerId">The customer created offline.</param>
    /// <param name="phoneE164">The phone in E.164.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, NOT_FOUND, or PHONE_TAKEN when another customer holds the phone.</returns>
    Task<Result> SetPhoneAsync(Guid customerId, string phoneE164, CancellationToken cancellationToken = default);
}
