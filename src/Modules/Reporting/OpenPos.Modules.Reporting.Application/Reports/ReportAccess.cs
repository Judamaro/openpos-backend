// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>
/// Rechecks, when an export job runs and when its result is read, that the creator of the job still holds the read permission of a sensitive report (margin,
/// inventory valuation) in every branch the stored parameters cover: a role or branch revoked after the job was queued must not leak the file.
/// </summary>
/// <param name="branchScope">The branch scope resolver of Identity.</param>
/// <param name="actor">The caller (the job creator while a worker runs the job).</param>
public sealed class ReportAccess(IBranchScopeResolver branchScope, ICurrentActor actor)
{
    /// <summary>Gets the permission that gates the reads of a report, when it is rechecked.</summary>
    /// <param name="report">The report name stored with the job.</param>
    /// <returns>The permission code, or null when the report keeps the authorization done when the job was created.</returns>
    public static string? ReadPermissionOf(string report) => report switch
    {
        "margin" => PermissionCodes.ReportsMarginRead,
        "inventory-valuation" => PermissionCodes.ReportsInventoryRead,
        _ => null,
    };

    /// <summary>Checks that the current actor still holds <paramref name="permission"/> in every branch of <paramref name="branchIds"/>.</summary>
    /// <param name="permission">The read permission of the report.</param>
    /// <param name="branchIds">The branches stored with the job, or null for every branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, or the scope failure.</returns>
    public async Task<Result> EnsureStillAllowedAsync(string permission, IReadOnlyList<Guid>? branchIds, CancellationToken cancellationToken = default)
    {
        var scope = await branchScope.ResolveAsync(actor.UserId ?? Guid.Empty, permission, cancellationToken);
        if (!scope.HasAny)
        {
            return ReportingErrors.NoBranchAccess(permission);
        }

        var covered = branchIds is null ? scope.AllBranches : branchIds.All(scope.Covers);
        return covered ? Result.Success() : ReportingErrors.BranchNotAllowed(permission);
    }
}
