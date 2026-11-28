// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Security;

/// <summary>Masks anything shaped like a payment card number so it never reaches logs or the audit trail (PAG-05 RN-3).</summary>
public static class PanRedactor
{
    /// <summary>Builds the replacement text for a detected card number, keeping only the last four digits.</summary>
    /// <param name="match">Detected card number.</param>
    /// <returns>The masked representation.</returns>
    public static string Mask(PanMatch match) => $"[PAN ****{match.Last4}]";

    /// <summary>Replaces every card number found in <paramref name="text"/> with its masked form.</summary>
    /// <param name="text">Free text, possibly null.</param>
    /// <returns>The text with card numbers masked; the input itself when nothing was found.</returns>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(text))]
    public static string? Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var matches = SensitiveDataDetector.Find(text);
        if (matches.Count == 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        var cursor = 0;
        foreach (var match in matches)
        {
            sb.Append(text, cursor, match.Start - cursor).Append(Mask(match));
            cursor = match.Start + match.Length;
        }

        return sb.Append(text, cursor, text.Length - cursor).ToString();
    }
}
