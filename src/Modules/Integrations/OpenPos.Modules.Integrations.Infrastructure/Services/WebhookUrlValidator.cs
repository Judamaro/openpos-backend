// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Validates webhook URLs: the syntactic rules, then the addresses the host resolves to (RN-1 of API-02).</summary>
/// <param name="policy">The outbound network policy.</param>
internal sealed class WebhookUrlValidator(OutboundNetworkPolicy policy) : IWebhookUrlValidator
{
    /// <inheritdoc />
    public async Task<Result> ValidateAsync(string url, CancellationToken cancellationToken)
    {
        var reason = WebhookUrlRules.Check(url, policy.AllowInsecureHttp, out var uri);
        if (reason is not null)
        {
            return WebhookErrors.UrlInvalid(reason);
        }

        var (_, blocked) = await policy.ResolveAsync(uri!.DnsSafeHost, cancellationToken);
        return blocked is null ? Result.Success() : WebhookErrors.UrlInvalid(blocked);
    }
}
