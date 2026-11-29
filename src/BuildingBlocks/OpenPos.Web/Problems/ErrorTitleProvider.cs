// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Problems;

/// <summary>Localized Problem Details titles (OSS-03): Spanish (default) and English, chosen from <c>Accept-Language</c>.</summary>
public sealed class ErrorTitleProvider
{
    private static readonly string[] Supported = ["es", "en"];
    private readonly ResourceManager _resources = new("OpenPos.Web.Resources.ErrorTitles", typeof(ErrorTitleProvider).Assembly);

    /// <summary>Resolves the best supported language (<c>es</c> or <c>en</c>) for an Accept-Language header, falling back to Spanish.</summary>
    /// <param name="acceptLanguage">The raw <c>Accept-Language</c> header value, if any.</param>
    /// <returns>The two-letter language code to use.</returns>
    public static string ResolveLanguage(string? acceptLanguage)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguage) || !StringWithQualityHeaderValue.TryParseList(acceptLanguage.Split(','), out var values))
        {
            return "es";
        }

        foreach (var value in values.Where(header => header.Quality is null or > 0).OrderByDescending(header => header.Quality ?? 1.0))
        {
            var primary = value.Value.Value?.Split('-')[0].ToLowerInvariant();
            if (primary is not null && Supported.Contains(primary))
            {
                return primary;
            }
        }

        return "es";
    }

    /// <summary>Looks up the localized title of an error code.</summary>
    /// <param name="code">The stable error code (Annex C).</param>
    /// <param name="language">The language code, normally from <see cref="ResolveLanguage"/>.</param>
    /// <returns>The localized title, the Spanish one when the language lacks it, or the code itself when no title exists.</returns>
    public string GetTitle(string code, string language)
    {
        try
        {
            var culture = CultureInfo.GetCultureInfo(language);
            return _resources.GetString(code, culture) ?? _resources.GetString(code, CultureInfo.GetCultureInfo("es")) ?? code;
        }
        catch (CultureNotFoundException)
        {
            return _resources.GetString(code) ?? code;
        }
    }
}
