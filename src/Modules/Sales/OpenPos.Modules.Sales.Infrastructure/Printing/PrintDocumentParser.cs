// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Turns the text a template rendered (with command markers) into <see cref="PrintOp"/>s.</summary>
internal static class PrintDocumentParser
{
    /// <summary>Parses the rendered text.</summary>
    /// <param name="rendered">The Mustache output.</param>
    /// <returns>The operations in order.</returns>
    public static IReadOnlyList<PrintOp> Parse(string rendered)
    {
        var ops = new List<PrintOp>();
        var align = PrintAlign.Left;
        var big = false;
        var bold = false;
        var line = new System.Text.StringBuilder();
        var lineAlign = align;
        var lineBig = big;
        var lineHasVisible = false;
        var swallowNewline = false;
        var boldOpen = false;

        void Flush()
        {
            if (line.Length > 0 || lineHasVisible)
            {
                if (boldOpen)
                {
                    line.Append(PrintMarkers.BoldOff);
                    boldOpen = false;
                }

                ops.Add(new PrintOp(PrintOpKind.Text, line.ToString(), Align: lineAlign, Big: lineBig));
            }

            line.Clear();
            lineHasVisible = false;
        }

        void Newline()
        {
            if (swallowNewline)
            {
                swallowNewline = false;
                return;
            }

            if (line.Length == 0 && !lineHasVisible)
            {
                ops.Add(new PrintOp(PrintOpKind.Text));
            }
            else
            {
                Flush();
            }
        }

        for (var index = 0; index < rendered.Length; index++)
        {
            var current = rendered[index];
            switch (current)
            {
                case '\r':
                    break;
                case '\n':
                    Newline();
                    break;
                case PrintMarkers.BoldOn:
                    bold = true;
                    if (lineHasVisible && !boldOpen)
                    {
                        line.Append(current);
                        boldOpen = true;
                    }

                    break;
                case PrintMarkers.BoldOff:
                    bold = false;
                    if (boldOpen)
                    {
                        line.Append(current);
                        boldOpen = false;
                    }

                    break;
                case PrintMarkers.CenterOn:
                    align = PrintAlign.Center;
                    break;
                case PrintMarkers.RightOn:
                    align = PrintAlign.Right;
                    break;
                case PrintMarkers.CenterOff or PrintMarkers.RightOff:
                    align = PrintAlign.Left;
                    break;
                case PrintMarkers.BigOn:
                    big = true;
                    break;
                case PrintMarkers.BigOff:
                    big = false;
                    break;
                case PrintMarkers.ColsOn:
                {
                    var end = rendered.IndexOf(PrintMarkers.ColsOff, index + 1);
                    end = end < 0 ? rendered.Length : end;
                    var inner = rendered[(index + 1)..end];
                    var rowBold = bold || inner.Contains(PrintMarkers.BoldOn);
                    var clean = new string([.. inner.Where(character => !PrintMarkers.IsMarker(character) && character != '\n' && character != '\r')]);
                    var bar = clean.IndexOf('|');
                    ops.Add(new PrintOp(PrintOpKind.Columns, bar < 0 ? clean : clean[..bar], bar < 0 ? string.Empty : clean[(bar + 1)..], Bold: rowBold));
                    index = end;
                    swallowNewline = true;
                    break;
                }

                case PrintMarkers.QrOn:
                {
                    var end = rendered.IndexOf(PrintMarkers.QrOff, index + 1);
                    end = end < 0 ? rendered.Length : end;
                    ops.Add(new PrintOp(PrintOpKind.Qr, rendered[(index + 1)..end].Trim()));
                    index = end;
                    swallowNewline = true;
                    break;
                }

                case PrintMarkers.Rule:
                    Flush();
                    ops.Add(new PrintOp(PrintOpKind.Rule));
                    swallowNewline = true;
                    break;
                case PrintMarkers.Cut:
                    Flush();
                    ops.Add(new PrintOp(PrintOpKind.Cut));
                    swallowNewline = true;
                    break;
                case PrintMarkers.Drawer:
                    Flush();
                    ops.Add(new PrintOp(PrintOpKind.Drawer));
                    swallowNewline = true;
                    break;
                case PrintMarkers.Logo:
                    Flush();
                    ops.Add(new PrintOp(PrintOpKind.Logo));
                    swallowNewline = true;
                    break;
                default:
                    if (!lineHasVisible && line.Length == 0)
                    {
                        lineAlign = align;
                        lineBig = big;
                    }

                    lineHasVisible = true;
                    swallowNewline = false;
                    if (bold && !boldOpen)
                    {
                        line.Append(PrintMarkers.BoldOn);
                        boldOpen = true;
                    }

                    line.Append(current);
                    break;
            }
        }

        Flush();
        return ops;
    }
}
