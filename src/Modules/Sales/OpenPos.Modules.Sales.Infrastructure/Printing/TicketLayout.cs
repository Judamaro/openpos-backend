// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Lays the operations out for a paper width: wraps, aligns, fills columns and rules. The output only has Text, Qr, Logo, Cut and Drawer ops.</summary>
internal static class TicketLayout
{
    /// <summary>Lays the job out.</summary>
    /// <param name="ops">The parsed operations.</param>
    /// <param name="columns">Characters per line (32 or 48).</param>
    /// <returns>The laid out operations.</returns>
    public static IReadOnlyList<PrintOp> Layout(IReadOnlyList<PrintOp> ops, int columns)
    {
        var result = new List<PrintOp>();
        foreach (var op in ops)
        {
            switch (op.Kind)
            {
                case PrintOpKind.Text:
                {
                    var width = op.Big ? columns / 2 : columns;
                    foreach (var wrapped in LineWrapper.Wrap(op.Text, width))
                    {
                        result.Add(new PrintOp(PrintOpKind.Text, LineWrapper.Align(wrapped, width, op.Align), Big: op.Big));
                    }

                    break;
                }

                case PrintOpKind.Columns:
                    AddColumns(result, op, columns);
                    break;
                case PrintOpKind.Rule:
                    result.Add(new PrintOp(PrintOpKind.Text, new string('-', columns)));
                    break;
                default:
                    result.Add(op);
                    break;
            }
        }

        return result;
    }

    private static void AddColumns(List<PrintOp> result, PrintOp op, int columns)
    {
        var right = op.Right.Trim();
        var left = op.Text.TrimEnd();
        string Style(string text) => op.Bold ? PrintMarkers.BoldOn + text + PrintMarkers.BoldOff : text;

        if (right.Length >= columns - 4)
        {
            foreach (var wrapped in LineWrapper.Wrap(left, columns))
            {
                result.Add(new PrintOp(PrintOpKind.Text, Style(wrapped)));
            }

            result.Add(new PrintOp(PrintOpKind.Text, Style(LineWrapper.Align(right, columns, PrintAlign.Right))));
            return;
        }

        var leftWidth = columns - right.Length - 1;
        var lines = LineWrapper.Wrap(left, leftWidth);
        for (var index = 0; index < lines.Count - 1; index++)
        {
            result.Add(new PrintOp(PrintOpKind.Text, Style(lines[index])));
        }

        var last = lines[^1];
        var gap = Math.Max(columns - last.Length - right.Length, 1);
        result.Add(new PrintOp(PrintOpKind.Text, Style(last + new string(' ', gap) + right)));
    }
}
