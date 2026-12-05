// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>The event type filters of a subscription: an exact type (<c>sale.completed</c>), a prefix wildcard (<c>sale.*</c>) or everything (<c>*</c>).</summary>
public static class EventTypePattern
{
    /// <summary>Everything.</summary>
    public const string All = "*";

    /// <summary>Whether a pattern is syntactically a wildcard (<c>*</c> or ends with <c>.*</c>).</summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>True for a wildcard.</returns>
    public static bool IsWildcard(string pattern) => pattern == All || pattern.EndsWith(".*", StringComparison.Ordinal);

    /// <summary>Whether an event type matches a pattern.</summary>
    /// <param name="pattern">An exact type, <c>prefix.*</c> or <c>*</c>.</param>
    /// <param name="eventType">The wire name of the event.</param>
    /// <returns>True when the pattern selects the event.</returns>
    public static bool Matches(string pattern, string eventType)
    {
        if (pattern == All)
        {
            return true;
        }

        return pattern.EndsWith(".*", StringComparison.Ordinal)
            ? eventType.StartsWith(pattern.AsSpan(0, pattern.Length - 1), StringComparison.Ordinal)
            : string.Equals(pattern, eventType, StringComparison.Ordinal);
    }

    /// <summary>Whether any pattern of a list matches an event type.</summary>
    /// <param name="patterns">The patterns of a subscription.</param>
    /// <param name="eventType">The wire name of the event.</param>
    /// <returns>True when at least one pattern selects the event.</returns>
    public static bool MatchesAny(IEnumerable<string> patterns, string eventType) => patterns.Any(pattern => Matches(pattern, eventType));
}
