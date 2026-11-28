// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Security;

/// <summary>How a permission requirement was satisfied.</summary>
/// <param name="ViaOverride">True when a supervisor override grant was used instead of the actor's own permission.</param>
/// <param name="AuthorizedBy">Supervisor that granted the override, when one was used.</param>
public sealed record PermissionDecision(bool ViaOverride, Guid? AuthorizedBy);

/// <summary>Evaluates whether the current actor may perform an operation.</summary>
public interface IPermissionEvaluator
{
    /// <summary>Checks whether the current actor holds a permission.</summary>
    /// <param name="permission">Permission code.</param>
    /// <returns>True when the actor holds the permission.</returns>
    bool Has(string permission);

    /// <summary>
    /// Succeeds when the actor holds the permission, or when a valid override grant for it was presented.
    /// Fails with FORBIDDEN (detail = permission name) otherwise.
    /// </summary>
    /// <param name="permission">Permission code required.</param>
    /// <returns>How the requirement was satisfied, or a failure.</returns>
    Result<PermissionDecision> RequireOrOverride(string permission);

    /// <summary>
    /// Like <see cref="RequireOrOverride"/> but also consumes the request's <c>X-Override-Token</c> (single use, 60 s, bound to the
    /// permission, issued by a supervisor holding it) when the actor lacks a sensitive permission. An invalid, used or expired token
    /// fails with OVERRIDE_INVALID. On success the grant is exposed through <see cref="ICurrentActor.OverrideGrant"/>.
    /// </summary>
    /// <param name="permission">Permission code required.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How the requirement was satisfied, or a failure.</returns>
    Task<Result<PermissionDecision>> RequireOrOverrideAsync(string permission, CancellationToken cancellationToken = default);
}

/// <summary>Port implemented by the Identity module: atomically consumes an override token for a permission.</summary>
public interface IOverrideTokenConsumer
{
    /// <summary>Returns the grant, or OVERRIDE_INVALID when the token is unknown, expired, used or bound to another permission.</summary>
    /// <param name="token">Raw override token.</param>
    /// <param name="permission">Permission the token must be bound to.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The grant, or an OVERRIDE_INVALID failure.</returns>
    Task<Result<OverrideGrant>> ConsumeAsync(string token, string permission, CancellationToken cancellationToken = default);
}

/// <summary>Knows which permissions are sensitive (star in Annex A): always audited, may require override.</summary>
public interface ISensitivePermissionCatalog
{
    /// <summary>Returns true when the permission is sensitive.</summary>
    /// <param name="permission">Permission code.</param>
    /// <returns>True when the permission is sensitive.</returns>
    bool IsSensitive(string permission);
}
