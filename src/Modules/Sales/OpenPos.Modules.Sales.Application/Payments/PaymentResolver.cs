// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Payments;

/// <summary>
/// Joins the payments the client sent with the payment-method catalog: the method must exist, be active and offered in the branch, and must not
/// be a plugin method (MVP). Also checks the payment ids and the optional transfer proof.
/// </summary>
/// <param name="methods">The payment-method catalog of Cash.</param>
/// <param name="sales">The sales.</param>
/// <param name="assets">The asset store.</param>
internal sealed class PaymentResolver(IPaymentMethodCatalog methods, ISaleRepository sales, IAssetStore assets)
{
    /// <summary>Resolves the payments of a sale.</summary>
    /// <param name="branchId">The branch of the sale.</param>
    /// <param name="requests">The payments the client sent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The inputs for the planner, or the first problem.</returns>
    public async Task<Result<IReadOnlyList<PaymentInput>>> ResolveAsync(Guid branchId, IReadOnlyList<PaymentRequest> requests, CancellationToken cancellationToken)
    {
        var catalog = (await methods.GetByIdsAsync(requests.Select(request => request.MethodId), cancellationToken)).ToDictionary(method => method.Id);
        var seen = new HashSet<Guid>();
        for (var index = 0; index < requests.Count; index++)
        {
            if (requests[index].Id is { } duplicate && !seen.Add(duplicate))
            {
                return SaleErrors.PaymentIdTaken(index);
            }
        }

        var existing = seen.Count == 0 ? new HashSet<Guid>() : await sales.FindExistingPaymentIdsAsync(seen, cancellationToken);
        var inputs = new List<PaymentInput>(requests.Count);
        for (var index = 0; index < requests.Count; index++)
        {
            var request = requests[index];
            if (request.Id is { } id && existing.Contains(id))
            {
                return SaleErrors.PaymentIdTaken(index);
            }

            if (!catalog.TryGetValue(request.MethodId, out var method))
            {
                return SaleErrors.PaymentMethodUnavailable(index, "the payment method does not exist");
            }

            if (!method.IsActive)
            {
                return SaleErrors.PaymentMethodUnavailable(index, $"the payment method '{method.Name}' is not active");
            }

            if (!method.IsAvailableIn(branchId))
            {
                return SaleErrors.PaymentMethodUnavailable(index, $"the payment method '{method.Name}' is not offered in this branch");
            }

            if (!string.IsNullOrWhiteSpace(method.PluginProvider))
            {
                return SaleErrors.PaymentMethodUnavailable(index, $"the payment method '{method.Name}' is processed by a plugin, which is not available");
            }

            var kind = ToKind(method.Kind);
            if (request.ProofAssetId is { } proof)
            {
                if (kind != PaymentKind.Transfer)
                {
                    return SaleErrors.InvalidProof(index, "only a transfer can carry a proof of payment");
                }

                if (await assets.GetInfoAsync(proof, cancellationToken) is null)
                {
                    return SaleErrors.InvalidProof(index, "the asset does not exist");
                }
            }

            if ((request.CardBrand is not null || request.Last4 is not null) && kind != PaymentKind.Card)
            {
                return Error.Validation(
                    $"payments[{index}].{(request.CardBrand is not null ? "card_brand" : "last4")}",
                    "card_brand and last4 are only allowed on card payments",
                    "invalid");
            }

            inputs.Add(new PaymentInput(
                request.Id,
                method.Id,
                method.Code,
                method.Name,
                kind,
                method.RequiresReference,
                method.OpensDrawer,
                request.Amount,
                request.TenderedAmount,
                request.Reference,
                request.ProofAssetId,
                request.ProviderTransactionId,
                request.CardBrand is null ? null : ParseBrand(request.CardBrand),
                request.Last4));
        }

        return inputs;
    }

    /// <summary>Parses a card brand sent by the client (UPPER_SNAKE or any casing); numbers are not accepted.</summary>
    /// <param name="value">The text.</param>
    /// <param name="brand">The brand when valid.</param>
    /// <returns>True when the text names a brand.</returns>
    public static bool TryParseBrand(string value, out CardBrand brand)
    {
        // Exactly one defined name: Enum.TryParse would also take "VISA,AMEX" or "1" (combined and numeric values).
        brand = default;
        var name = value.Trim();
        foreach (var candidate in Enum.GetNames<CardBrand>())
        {
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
            {
                brand = Enum.Parse<CardBrand>(candidate);
                return true;
            }
        }

        return false;
    }

    private static CardBrand ParseBrand(string value) => TryParseBrand(value, out var brand) ? brand : CardBrand.Other;

    /// <summary>Maps the kind of the Cash contract to the Sales kind.</summary>
    /// <param name="kind">The kind of the contract.</param>
    /// <returns>The kind.</returns>
    public static PaymentKind ToKind(PaymentMethodKind kind) => Enum.Parse<PaymentKind>(kind.ToString());
}
