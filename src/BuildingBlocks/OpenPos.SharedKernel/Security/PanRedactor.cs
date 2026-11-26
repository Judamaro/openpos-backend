// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text;

namespace OpenPos.SharedKernel.Security;

/// <summary>Masks anything shaped like a payment card number so it never reaches logs or the audit trail (PAG-05 RN-3).</summary>
public static class PanRedactor
{
    public static string Mask(PanMatch match) => $"[PAN ****{match.Last4}]";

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
