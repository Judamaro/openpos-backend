// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Resolves payment methods for <c>complete</c> (PAG-01). Joins the caller's transaction.</summary>
public interface IPaymentMethodCatalog
{
    /// <summary>The methods that exist among <paramref name="ids"/> (active or not), in no particular order.</summary>
    /// <param name="ids">The payment method ids.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The methods that exist.</returns>
    Task<IReadOnlyList<PaymentMethodInfo>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>The methods that exist among <paramref name="codes"/> (case-insensitive: the spec example sends <c>"cash"</c> as <c>method_id</c>).</summary>
    /// <param name="codes">The payment method codes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The methods that exist.</returns>
    Task<IReadOnlyList<PaymentMethodInfo>> GetByCodesAsync(IEnumerable<string> codes, CancellationToken cancellationToken = default);

    /// <summary>Active methods offered in the branch (null = every active method), by <c>sort_order</c>.</summary>
    /// <param name="branchId">The branch, or <c>null</c> for every active method.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The active methods.</returns>
    Task<IReadOnlyList<PaymentMethodInfo>> ListActiveAsync(Guid? branchId = null, CancellationToken cancellationToken = default);
}
