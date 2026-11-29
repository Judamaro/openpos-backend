// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>
/// ESC/POS: <c>ESC @</c> reset, <c>ESC t n</c> codepage, <c>ESC E</c> bold, <c>GS !</c> size, <c>GS ( k</c> QR, <c>GS v 0</c> logo,
/// <c>GS V B 0</c> feed and cut, <c>ESC p 0 25 250</c> drawer pulse. Text is encoded in the codepage of the printer.
/// </summary>
internal sealed class EscPosTicketRenderer : ITicketRenderer
{
    /// <inheritdoc />
    public byte[] Render(IReadOnlyList<PrintOp> ops, PrinterProfile profile, byte[]? logoPng)
    {
        var (encoding, table) = CodepageMap.For(profile.Codepage);
        var output = new List<byte> { 0x1B, 0x40, 0x1B, 0x74, table };
        foreach (var op in ops)
        {
            switch (op.Kind)
            {
                case PrintOpKind.Text:
                    AddText(output, op, encoding);
                    break;
                case PrintOpKind.Qr:
                    AddQr(output, op.Text);
                    break;
                case PrintOpKind.Logo:
                    if (logoPng is not null)
                    {
                        output.AddRange([0x1B, 0x61, 0x01]);
                        output.AddRange(LogoRasterizer.ToCommand(logoPng, profile.PaperWidth));
                        output.AddRange([0x1B, 0x61, 0x00]);
                    }

                    break;
                case PrintOpKind.Cut:
                    output.AddRange([0x1D, 0x56, 0x42, 0x00]);
                    break;
                case PrintOpKind.Drawer:
                    output.AddRange([0x1B, 0x70, 0x00, 0x19, 0xFA]);
                    break;
            }
        }

        return [.. output];
    }

    private static void AddText(List<byte> output, PrintOp op, System.Text.Encoding encoding)
    {
        if (op.Big)
        {
            output.AddRange([0x1D, 0x21, 0x11]);
        }

        var run = new System.Text.StringBuilder();
        void FlushRun()
        {
            if (run.Length > 0)
            {
                output.AddRange(encoding.GetBytes(run.ToString().Normalize(System.Text.NormalizationForm.FormC)));
                run.Clear();
            }
        }

        foreach (var character in op.Text)
        {
            if (character == PrintMarkers.BoldOn || character == PrintMarkers.BoldOff)
            {
                FlushRun();
                output.AddRange([0x1B, 0x45, character == PrintMarkers.BoldOn ? (byte)1 : (byte)0]);
            }
            else if (!PrintMarkers.IsMarker(character))
            {
                run.Append(character);
            }
        }

        FlushRun();
        output.Add(0x0A);
        if (op.Big)
        {
            output.AddRange([0x1D, 0x21, 0x00]);
        }
    }

    private static void AddQr(List<byte> output, string content)
    {
        var data = System.Text.Encoding.UTF8.GetBytes(content);
        var length = data.Length + 3;
        output.AddRange([0x1B, 0x61, 0x01]);
        output.AddRange([0x1D, 0x28, 0x6B, 0x04, 0x00, 0x31, 0x41, 0x32, 0x00]);
        output.AddRange([0x1D, 0x28, 0x6B, 0x03, 0x00, 0x31, 0x43, 0x06]);
        output.AddRange([0x1D, 0x28, 0x6B, 0x03, 0x00, 0x31, 0x45, 0x31]);
        output.AddRange([0x1D, 0x28, 0x6B, (byte)(length & 0xFF), (byte)(length >> 8), 0x31, 0x50, 0x30]);
        output.AddRange(data);
        output.AddRange([0x1D, 0x28, 0x6B, 0x03, 0x00, 0x31, 0x51, 0x30]);
        output.AddRange([0x1B, 0x61, 0x00]);
    }
}
