// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Plain UTF-8 text: the same layout without control codes (for previews, logs and clients without a thermal printer).</summary>
internal sealed class TextTicketRenderer : ITicketRenderer
{
    /// <inheritdoc />
    public byte[] Render(IReadOnlyList<PrintOp> ops, PrinterProfile profile, byte[]? logoPng)
    {
        var text = new System.Text.StringBuilder();
        foreach (var op in ops)
        {
            switch (op.Kind)
            {
                case PrintOpKind.Text:
                    text.Append(new string([.. op.Text.Where(character => !PrintMarkers.IsMarker(character))])).Append('\n');
                    break;
                case PrintOpKind.Qr:
                    text.Append("[QR] ").Append(op.Text).Append('\n');
                    break;
                case PrintOpKind.Logo:
                    text.Append("[LOGO]\n");
                    break;
                case PrintOpKind.Cut:
                    text.Append(new string('-', profile.Columns)).Append('\n');
                    break;
            }
        }

        return System.Text.Encoding.UTF8.GetBytes(text.ToString());
    }
}
