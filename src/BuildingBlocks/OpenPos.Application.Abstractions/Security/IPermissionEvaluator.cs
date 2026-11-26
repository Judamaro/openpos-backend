// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.Application.Abstractions.Security;

/// <summary>How a permission requirement was satisfied.</summary>
public sealed record PermissionDecision(bool ViaOverride, Guid? AuthorizedBy);

public interface IPermissionEvaluator
{
    bool Has(string permission);

    /// <summary>
    /// Succeeds when the actor holds the permission, or when a valid override grant for it was presented.
    /// Fails with FORBIDDEN (detail = permission name) otherwise.
    /// </summary>
    Result<PermissionDecision> RequireOrOverride(string permission);
}

/// <summary>Knows which permissions are sensitive (star in Annex A): always audited, may require override.</summary>
public interface ISensitivePermissionCatalog
{
    bool IsSensitive(string permission);
}
