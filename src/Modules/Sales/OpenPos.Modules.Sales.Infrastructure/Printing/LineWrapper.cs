// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Word wrapping and padding of lines that carry bold markers (zero width).</summary>
internal static class LineWrapper
{
    /// <summary>Visible length (markers do not count).</summary>
    /// <param name="styled">The text.</param>
    /// <returns>The number of columns.</returns>
    public static int VisibleLength(string styled) => styled.Count(character => !PrintMarkers.IsMarker(character));

    /// <summary>Wraps at word boundaries to <paramref name="width"/> columns (hard break for longer words), keeping bold across breaks.</summary>
    /// <param name="styled">The text.</param>
    /// <param name="width">The columns.</param>
    /// <returns>The lines, at least one.</returns>
    public static IReadOnlyList<string> Wrap(string styled, int width)
    {
        var lines = new List<string>();
        var bold = false;
        var current = new System.Text.StringBuilder();
        var visible = 0;

        void Break()
        {
            if (bold)
            {
                current.Append(PrintMarkers.BoldOff);
            }

            lines.Add(current.ToString().TrimEnd());
            current.Clear();
            visible = 0;
            if (bold)
            {
                current.Append(PrintMarkers.BoldOn);
            }
        }

        foreach (var word in SplitWords(styled))
        {
            var wordLength = VisibleLength(word);
            var isSpace = word.Length > 0 && word.All(character => character == ' ');
            if (isSpace)
            {
                if (visible + wordLength <= width)
                {
                    current.Append(word);
                    visible += wordLength;
                }

                continue;
            }

            if (visible > 0 && visible + wordLength > width)
            {
                Break();
            }

            foreach (var character in word)
            {
                if (character == PrintMarkers.BoldOn)
                {
                    bold = true;
                    current.Append(character);
                }
                else if (character == PrintMarkers.BoldOff)
                {
                    bold = false;
                    current.Append(character);
                }
                else
                {
                    if (visible == width)
                    {
                        Break();
                    }

                    current.Append(character);
                    visible++;
                }
            }
        }

        lines.Add(current.ToString().TrimEnd());
        return lines;
    }

    /// <summary>Pads a line to the alignment inside <paramref name="width"/> columns.</summary>
    /// <param name="line">The line.</param>
    /// <param name="width">The columns.</param>
    /// <param name="align">The alignment.</param>
    /// <returns>The padded line.</returns>
    public static string Align(string line, int width, PrintAlign align)
    {
        var free = Math.Max(width - VisibleLength(line), 0);
        return align switch
        {
            PrintAlign.Center => new string(' ', free / 2) + line,
            PrintAlign.Right => new string(' ', free) + line,
            _ => line,
        };
    }

    private static IEnumerable<string> SplitWords(string text)
    {
        var word = new System.Text.StringBuilder();
        var space = false;
        foreach (var character in text)
        {
            var isSpace = character == ' ';
            if (word.Length > 0 && isSpace != space && !PrintMarkers.IsMarker(character))
            {
                yield return word.ToString();
                word.Clear();
            }

            if (!PrintMarkers.IsMarker(character))
            {
                space = isSpace;
            }

            word.Append(character);
        }

        if (word.Length > 0)
        {
            yield return word.ToString();
        }
    }
}
