// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Maps the codepage name of a printer to the .NET code page and to the <c>ESC t n</c> table number of ESC/POS.</summary>
internal static class CodepageMap
{
    static CodepageMap() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

    /// <summary>The encoding of a codepage (characters it cannot encode become '?').</summary>
    /// <param name="codepage">The name, e.g. CP858.</param>
    /// <returns>The .NET encoding and the ESC t table number.</returns>
    public static (System.Text.Encoding Encoding, byte Table) For(string codepage)
    {
        var (page, table) = codepage.ToUpperInvariant() switch
        {
            "CP437" => (437, (byte)0),
            "CP850" => (850, (byte)2),
            "CP860" => (860, (byte)3),
            "CP863" => (863, (byte)4),
            "CP865" => (865, (byte)5),
            "CP1252" => (1252, (byte)16),
            _ => (858, (byte)19),
        };
        return (System.Text.Encoding.GetEncoding(page, System.Text.EncoderFallback.ReplacementFallback, System.Text.DecoderFallback.ReplacementFallback), table);
    }
}
