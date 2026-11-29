// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Printing;

/// <summary>
/// Checks that a print template is logic-less Mustache (TIC-01 RN-3): variables, sections, inverted sections and comments. Partials and delimiter
/// changes are rejected. Reports the line and column of the first problem (TEMPLATE_INVALID).
/// </summary>
public static class TemplateSyntaxValidator
{
    /// <summary>The longest body a template may have.</summary>
    public const int MaxLength = 20000;

    private static bool IsNameChar(char value) => char.IsAsciiLetterOrDigit(value) || value is '_' or '.' or '-';

    /// <summary>Validates a template body.</summary>
    /// <param name="body">The body.</param>
    /// <returns>Success, or TEMPLATE_INVALID with the line and column.</returns>
    public static Result Validate(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return PrintingErrors.TemplateInvalid("The template is empty", 1, 1);
        }

        if (body.Length > MaxLength)
        {
            return PrintingErrors.TemplateInvalid($"The template is longer than {MaxLength} characters", 1, 1);
        }

        var open = new Stack<(string Name, int Line, int Column)>();
        var line = 1;
        var column = 1;
        var index = 0;
        while (index < body.Length)
        {
            var current = body[index];
            if (current == '\n')
            {
                line++;
                column = 1;
                index++;
                continue;
            }

            if (current != '{' || index + 1 >= body.Length || body[index + 1] != '{')
            {
                column++;
                index++;
                continue;
            }

            var tagLine = line;
            var tagColumn = column;
            var triple = index + 2 < body.Length && body[index + 2] == '{';
            var closer = triple ? "}}}" : "}}";
            var end = body.IndexOf(closer, index + (triple ? 3 : 2), StringComparison.Ordinal);
            if (end < 0)
            {
                return PrintingErrors.TemplateInvalid("Unclosed tag: missing '" + closer + "'", tagLine, tagColumn);
            }

            var inner = body[(index + (triple ? 3 : 2))..end].Trim();
            var checkedTag = CheckTag(inner, triple, open, tagLine, tagColumn);
            if (checkedTag.IsFailure)
            {
                return checkedTag;
            }

            foreach (var skipped in body.AsSpan(index, end + closer.Length - index))
            {
                if (skipped == '\n')
                {
                    line++;
                    column = 1;
                }
                else
                {
                    column++;
                }
            }

            index = end + closer.Length;
        }

        return open.TryPeek(out var unclosed)
            ? PrintingErrors.TemplateInvalid($"The section '{unclosed.Name}' is never closed", unclosed.Line, unclosed.Column)
            : Result.Success();
    }

    private static Result CheckTag(string inner, bool triple, Stack<(string Name, int Line, int Column)> open, int line, int column)
    {
        if (inner.Length == 0)
        {
            return PrintingErrors.TemplateInvalid("Empty tag", line, column);
        }

        var kind = triple ? '{' : inner[0];
        var name = kind is '#' or '^' or '/' or '&' or '!' or '>' or '=' ? inner[1..].Trim() : inner;
        switch (kind)
        {
            case '!':
                return Result.Success();
            case '>':
                return PrintingErrors.TemplateInvalid("Partials are not allowed in print templates", line, column);
            case '=':
                return PrintingErrors.TemplateInvalid("Changing the delimiters is not allowed in print templates", line, column);
        }

        if (name != "." && (name.Length == 0 || !name.All(IsNameChar)))
        {
            return PrintingErrors.TemplateInvalid($"'{name}' is not a valid name", line, column);
        }

        switch (kind)
        {
            case '#' or '^':
                open.Push((name, line, column));
                break;
            case '/':
                if (!open.TryPop(out var expected))
                {
                    return PrintingErrors.TemplateInvalid($"Unexpected closing tag '{name}'", line, column);
                }

                if (expected.Name != name)
                {
                    return PrintingErrors.TemplateInvalid($"Expected the closing tag '{expected.Name}' but found '{name}'", line, column);
                }

                break;
        }

        return Result.Success();
    }
}
