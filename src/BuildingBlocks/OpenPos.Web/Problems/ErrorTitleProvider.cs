// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Resources;
using Microsoft.Net.Http.Headers;

namespace OpenPos.Web.Problems;

/// <summary>Localized Problem Details titles (OSS-03): Spanish (default) and English, chosen from <c>Accept-Language</c>.</summary>
public sealed class ErrorTitleProvider
{
    private static readonly string[] Supported = ["es", "en"];
    private readonly ResourceManager _resources = new("OpenPos.Web.Resources.ErrorTitles", typeof(ErrorTitleProvider).Assembly);

    /// <summary>Resolves the best supported language (<c>es</c> or <c>en</c>) for an Accept-Language header, falling back to Spanish.</summary>
    public static string ResolveLanguage(string? acceptLanguage)
    {
        if (string.IsNullOrWhiteSpace(acceptLanguage) || !StringWithQualityHeaderValue.TryParseList(acceptLanguage.Split(','), out var values))
        {
            return "es";
        }

        foreach (var value in values.Where(v => v.Quality is null or > 0).OrderByDescending(v => v.Quality ?? 1.0))
        {
            var primary = value.Value.Value?.Split('-')[0].ToLowerInvariant();
            if (primary is not null && Supported.Contains(primary))
            {
                return primary;
            }
        }

        return "es";
    }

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
