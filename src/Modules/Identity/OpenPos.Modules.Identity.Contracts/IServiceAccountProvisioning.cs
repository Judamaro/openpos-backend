// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>The service account (and its immutable system role) that Identity keeps for a plugin (API-03).</summary>
/// <param name="UserId">The service account.</param>
/// <param name="RoleId">Its system role.</param>
/// <param name="Username">The username, <c>plugin:&lt;id&gt;</c>.</param>
public sealed record ProvisionedServiceAccount(Guid UserId, Guid RoleId, string Username);

/// <summary>An API key issued for a service account; the full key is only known at this moment.</summary>
/// <param name="KeyId">The identifier of the key.</param>
/// <param name="Key">The full key (<c>pos_sk_...</c>), shown once.</param>
public sealed record IssuedApiKey(Guid KeyId, string Key);

/// <summary>
/// Public API of Identity for the plugin service accounts (API-03). Every operation joins the caller's transaction, so installing a plugin creates
/// the account, the role and the key together or not at all. The role of a plugin is a system role: the roles API cannot change it.
/// </summary>
public interface IServiceAccountProvisioning
{
    /// <summary>
    /// Creates the service account <c>plugin:&lt;id&gt;</c> with a system role holding exactly <paramref name="permissions"/>. When the account exists
    /// (the plugin was uninstalled before) it is enabled again and its role gets the new permissions.
    /// </summary>
    /// <param name="pluginId">The plugin id.</param>
    /// <param name="permissions">The permission codes of the role; each must exist in the catalog.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The account, or VALIDATION_FAILED when a code is not in the catalog.</returns>
    Task<Result<ProvisionedServiceAccount>> CreateAsync(string pluginId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken = default);

    /// <summary>Makes the role of the account hold exactly <paramref name="permissions"/> (the tokens of the account become stale).</summary>
    /// <param name="userId">The service account.</param>
    /// <param name="permissions">The permission codes.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Success, or the error that rejected the request.</returns>
    Task<Result> UpdatePermissionsAsync(Guid userId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken = default);

    /// <summary>Enables or disables the account; a disabled account makes every call with its API keys fail with 401.</summary>
    /// <param name="userId">The service account.</param>
    /// <param name="enabled">True to enable, false to disable.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Success, or NOT_FOUND.</returns>
    Task<Result> SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>Issues an API key for the account (it holds the permissions of the account's role, no narrower scope).</summary>
    /// <param name="userId">The service account.</param>
    /// <param name="name">The display name of the key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The key, or NOT_FOUND.</returns>
    Task<Result<IssuedApiKey>> IssueApiKeyAsync(Guid userId, string name, CancellationToken cancellationToken = default);

    /// <summary>Revokes an API key; revoking one that is already revoked succeeds.</summary>
    /// <param name="keyId">The key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Success, or NOT_FOUND.</returns>
    Task<Result> RevokeApiKeyAsync(Guid keyId, CancellationToken cancellationToken = default);
}
