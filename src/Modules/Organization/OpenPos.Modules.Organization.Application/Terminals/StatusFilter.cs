// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Terminals;

/// <summary>Parses the <c>status</c> query parameter (ACTIVE or INACTIVE) of the branch and register lists.</summary>
internal static class StatusFilter
{
    /// <summary>Parses the filter; a blank value means no filter.</summary>
    /// <typeparam name="TStatus">The status enum (Active and Inactive members).</typeparam>
    /// <param name="raw">The raw query value.</param>
    /// <param name="status">The parsed status, or null for no filter.</param>
    /// <returns>False when the value is not ACTIVE or INACTIVE.</returns>
    public static bool TryParse<TStatus>(string? raw, out TStatus? status)
        where TStatus : struct, Enum
    {
        status = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        if (char.IsDigit(raw.Trim()[0]) || !Enum.TryParse<TStatus>(raw.Trim(), ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            return false;
        }

        status = parsed;
        return true;
    }

    /// <summary>The error returned for an unknown status value.</summary>
    /// <returns>VALIDATION_FAILED on the status field.</returns>
    public static Error Invalid() => Error.Validation("status", "must be ACTIVE or INACTIVE");
}
