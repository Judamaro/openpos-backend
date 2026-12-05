// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>The syntactic rules of a webhook URL: absolute, HTTPS (HTTP only when the installation allows it), a host, no credentials. The address of the host is checked separately, when resolving it.</summary>
public static class WebhookUrlRules
{
    /// <summary>Checks a URL.</summary>
    /// <param name="url">The URL as typed.</param>
    /// <param name="allowInsecureHttp">Whether <c>http://</c> is accepted (development and tests only).</param>
    /// <param name="uri">Receives the parsed URL when it is acceptable.</param>
    /// <returns>Null when the URL is acceptable, otherwise the reason it is not.</returns>
    public static string? Check(string? url, bool allowInsecureHttp, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(url))
        {
            return "is required";
        }

        if (url.Length > WebhookLimits.MaxUrl)
        {
            return $"must have at most {WebhookLimits.MaxUrl} characters";
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return "must be an absolute URL";
        }

        var httpsOnly = !allowInsecureHttp;
        if (parsed.Scheme != Uri.UriSchemeHttps && (httpsOnly || parsed.Scheme != Uri.UriSchemeHttp))
        {
            return httpsOnly ? "must use https" : "must use http or https";
        }

        if (parsed.UserInfo.Length > 0)
        {
            return "must not contain credentials";
        }

        if (parsed.Host.Length == 0)
        {
            return "must have a host";
        }

        uri = parsed;
        return null;
    }
}
