// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Reporting;

/// <summary>
/// Font resolver of the PDF output. PDFsharp does not bundle fonts, so this looks for a free TrueType family installed on the machine
/// (DejaVu Sans, Liberation Sans, Noto Sans, Arial...) in the usual directories or in <c>OPENPOS_FONT_DIR</c>, and maps every requested
/// family to it. The API image installs <c>fonts-dejavu-core</c>.
/// </summary>
public sealed class PdfFontResolver : IFontResolver
{
    private static readonly object Gate = new();
    private static bool _installed;

    private static readonly (string Regular, string Bold, string Italic, string BoldItalic)[] Families =
    [
        ("DejaVuSans.ttf", "DejaVuSans-Bold.ttf", "DejaVuSans-Oblique.ttf", "DejaVuSans-BoldOblique.ttf"),
        ("LiberationSans-Regular.ttf", "LiberationSans-Bold.ttf", "LiberationSans-Italic.ttf", "LiberationSans-BoldItalic.ttf"),
        ("NotoSans-Regular.ttf", "NotoSans-Bold.ttf", "NotoSans-Italic.ttf", "NotoSans-BoldItalic.ttf"),
        ("arial.ttf", "arialbd.ttf", "ariali.ttf", "arialbi.ttf"),
        ("Arial.ttf", "Arial Bold.ttf", "Arial Italic.ttf", "Arial Bold Italic.ttf"),
        ("Lato-Regular.ttf", "Lato-Bold.ttf", "Lato-Italic.ttf", "Lato-BoldItalic.ttf"),
    ];

    private readonly Dictionary<string, string> _files;
    private readonly (string Regular, string? Bold, string? Italic, string? BoldItalic) _family;

    private PdfFontResolver(Dictionary<string, string> files, (string, string?, string?, string?) family)
    {
        _files = files;
        _family = family;
    }

    /// <summary>Installs the resolver once per process.</summary>
    /// <exception cref="InvalidOperationException">No usable font family exists on the machine.</exception>
    public static void EnsureInstalled()
    {
        lock (Gate)
        {
            if (_installed)
            {
                return;
            }

            if (GlobalFontSettings.FontResolver is null)
            {
                GlobalFontSettings.FontResolver = Create();
            }

            _installed = true;
        }
    }

    /// <inheritdoc />
    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var face = (isBold, isItalic) switch
        {
            (true, true) => _family.BoldItalic ?? _family.Bold ?? _family.Italic ?? _family.Regular,
            (true, false) => _family.Bold ?? _family.Regular,
            (false, true) => _family.Italic ?? _family.Regular,
            _ => _family.Regular,
        };

        return new FontResolverInfo(face);
    }

    /// <inheritdoc />
    public byte[]? GetFont(string faceName) => _files.TryGetValue(faceName, out var path) ? File.ReadAllBytes(path) : null;

    private static PdfFontResolver Create()
    {
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in Roots().Where(Directory.Exists))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.ttf", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                {
                    index.TryAdd(Path.GetFileName(file), file);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // An unreadable directory only means fewer candidates.
            }
        }

        foreach (var (regular, bold, italic, boldItalic) in Families)
        {
            if (!index.ContainsKey(regular))
            {
                continue;
            }

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string? Pick(string name)
            {
                if (!index.TryGetValue(name, out var path))
                {
                    return null;
                }

                files[name] = path;
                return name;
            }

            var picked = (Pick(regular)!, Pick(bold), Pick(italic), Pick(boldItalic));
            return new PdfFontResolver(files, picked);
        }

        throw new InvalidOperationException(
            "No TrueType font family was found to render PDFs. Install fonts-dejavu-core (or Liberation / Noto Sans) or point OPENPOS_FONT_DIR to a folder with DejaVuSans.ttf.");
    }

    private static IEnumerable<string> Roots()
    {
        if (Environment.GetEnvironmentVariable("OPENPOS_FONT_DIR") is { Length: > 0 } custom)
        {
            yield return custom;
        }

        yield return "/usr/share/fonts";
        yield return "/usr/local/share/fonts";
        yield return "/Library/Fonts";
        yield return "/System/Library/Fonts";
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".fonts");
    }
}
