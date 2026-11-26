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

    /// <summary>
    /// Like <see cref="RequireOrOverride"/> but also consumes the request's <c>X-Override-Token</c> (single use, 60 s, bound to the
    /// permission, issued by a supervisor holding it) when the actor lacks a sensitive permission. An invalid, used or expired token
    /// fails with OVERRIDE_INVALID. On success the grant is exposed through <see cref="ICurrentActor.OverrideGrant"/>.
    /// </summary>
    Task<Result<PermissionDecision>> RequireOrOverrideAsync(string permission, CancellationToken cancellationToken = default);
}

/// <summary>Port implemented by the Identity module: atomically consumes an override token for a permission.</summary>
public interface IOverrideTokenConsumer
{
    /// <summary>Returns the grant, or OVERRIDE_INVALID when the token is unknown, expired, used or bound to another permission.</summary>
    Task<Result<OverrideGrant>> ConsumeAsync(string token, string permission, CancellationToken cancellationToken = default);
}

/// <summary>Knows which permissions are sensitive (star in Annex A): always audited, may require override.</summary>
public interface ISensitivePermissionCatalog
{
    bool IsSensitive(string permission);
}
