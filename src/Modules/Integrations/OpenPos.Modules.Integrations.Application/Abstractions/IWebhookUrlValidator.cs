// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>Checks that a webhook URL is acceptable: scheme, no credentials, and a host that does not resolve to a blocked address.</summary>
public interface IWebhookUrlValidator
{
    /// <summary>Validates a URL.</summary>
    /// <param name="url">The URL.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, or WEBHOOK_URL_INVALID.</returns>
    Task<Result> ValidateAsync(string url, CancellationToken cancellationToken);
}
