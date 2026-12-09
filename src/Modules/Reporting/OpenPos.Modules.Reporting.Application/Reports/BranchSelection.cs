// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>The branches a report reads: what the caller asked for, after the branch scope of the caller was applied.</summary>
/// <param name="BranchIds">The branches to read, or null for every branch.</param>
/// <param name="Requested">The branches the caller named in <c>branch_id</c>, or null when it asked for all (absent or <c>all</c>).</param>
public sealed record BranchSelection(IReadOnlyList<Guid>? BranchIds, IReadOnlyList<Guid>? Requested)
{
    /// <summary>The value of <c>branch_id</c> that means every branch of the scope.</summary>
    public const string All = "all";

    /// <summary>
    /// Reads the repeated <c>branch_id</c> of a report (OFF-04 RN-1): <c>?branch_id=a&amp;branch_id=b</c>, <c>branch_id=all</c> or nothing. <c>all</c> next to
    /// ids still means all; repeated ids count once.
    /// </summary>
    /// <param name="values">The raw values of the query string.</param>
    /// <returns>The branches named (empty for all), or a validation error when a value is neither a UUID nor <c>all</c>.</returns>
    public static Result<IReadOnlyList<Guid>> Parse(IEnumerable<string>? values)
    {
        var ids = new List<Guid>();
        var all = false;
        foreach (var raw in (values ?? []).SelectMany(value => (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            if (raw.Equals(All, StringComparison.OrdinalIgnoreCase))
            {
                all = true;
            }
            else if (Guid.TryParse(raw, out var id))
            {
                if (!ids.Contains(id))
                {
                    ids.Add(id);
                }
            }
            else
            {
                return Error.Validation("branch_id", "must be a UUID or 'all'", "invalid");
            }
        }

        return all ? Result<IReadOnlyList<Guid>>.Success([]) : ids;
    }

    /// <summary>Applies the branch scope of the caller to the branches asked for.</summary>
    /// <param name="requested">The branches named by the caller (empty for all).</param>
    /// <param name="scope">Where the caller holds the permission of the report.</param>
    /// <param name="permission">The permission, for the error.</param>
    /// <returns>The branches to read, or <c>FORBIDDEN</c> when one is outside the scope or the caller has none.</returns>
    public static Result<BranchSelection> Resolve(IReadOnlyList<Guid> requested, BranchScope scope, string permission)
    {
        if (!scope.HasAny)
        {
            return ReportingErrors.NoBranchAccess(permission);
        }

        if (requested.Count == 0)
        {
            return new BranchSelection(scope.AllBranches ? null : scope.BranchIds, null);
        }

        return requested.All(scope.Covers) ? new BranchSelection(requested, requested) : ReportingErrors.BranchNotAllowed(permission);
    }
}
