// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Provisioning;

/// <summary>Public contract used by Integrations: the service account, system role and API key of a plugin, inside the caller's transaction (API-03).</summary>
/// <param name="users">The user repository.</param>
/// <param name="roles">The role repository.</param>
/// <param name="keys">The API key repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="generator">Generates the secret of the key.</param>
/// <param name="hasher">Hashes the secret of the key.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="clock">The clock.</param>
internal sealed class ServiceAccountProvisioningService(
    IUserRepository users,
    IRoleRepository roles,
    IApiKeyRepository keys,
    IIdentityUnitOfWork unitOfWork,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IAuditLog audit,
    IEventBus events,
    IClock clock) : IServiceAccountProvisioning
{
    /// <inheritdoc />
    public async Task<Result<ProvisionedServiceAccount>> CreateAsync(string pluginId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken = default)
    {
        var unknown = await roles.GetUnknownPermissionCodesAsync(permissions, cancellationToken);
        if (unknown.Count > 0)
        {
            return RoleErrors.UnknownPermissions("permissions", unknown);
        }

        var username = Role.PluginCodePrefix + pluginId;
        var user = await users.GetByUsernameAsync(username, cancellationToken);
        var role = await roles.GetByCodeAsync(username, cancellationToken);
        if (user is { IsServiceAccount: false })
        {
            return UserErrors.InvalidUsername();
        }

        var created = user is null;
        var roleExisted = role is not null;
        if (role is null)
        {
            role = Role.CreateForPlugin(pluginId, permissions);
            roles.Add(role);
        }
        else
        {
            role.ReplacePermissions(permissions);
        }

        if (user is null)
        {
            user = User.CreateForPlugin(pluginId, "!plugin:" + Guid.NewGuid().ToString("N"));
            users.Add(user);
        }
        else
        {
            user.Enable();
        }

        user.Assign(role.Id, null);
        user.BumpPermVersion();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (roleExisted)
        {
            // A reinstall replaced the permissions: whoever else holds the role must not keep its cached ones.
            await roles.BumpPermVersionForRoleAsync(role.Id, cancellationToken);
        }

        await audit.RecordAsync(
            new AuditEntry(created ? "users.user.created" : "users.user.updated", "user", user.Id.ToString(), After: new { user.Username, service_account = true, permissions = permissions.Order().ToList() }),
            cancellationToken);
        if (created)
        {
            await events.PublishAsync(new UserCreated(user.Id, user.Username, user.FullName, true), cancellationToken: cancellationToken);
        }

        return new ProvisionedServiceAccount(user.Id, role.Id, user.Username);
    }

    /// <inheritdoc />
    public async Task<Result> UpdatePermissionsAsync(Guid userId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken = default)
    {
        var user = await users.GetAsync(userId, cancellationToken);
        if (user is null || !user.IsServiceAccount)
        {
            return UserErrors.NotFound();
        }

        var unknown = await roles.GetUnknownPermissionCodesAsync(permissions, cancellationToken);
        if (unknown.Count > 0)
        {
            return RoleErrors.UnknownPermissions("permissions", unknown);
        }

        var role = await roles.GetByCodeAsync(user.Username, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound();
        }

        var (added, removed) = role.ReplacePermissions(permissions);
        user.BumpPermVersion();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await roles.BumpPermVersionForRoleAsync(role.Id, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("users.role.updated", "role", role.Id.ToString(), After: new { role.Code, added, removed }),
            cancellationToken);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result> SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken = default)
    {
        var user = await users.GetAsync(userId, cancellationToken);
        if (user is null || !user.IsServiceAccount)
        {
            return UserErrors.NotFound();
        }

        if (enabled)
        {
            user.Enable();
        }
        else
        {
            user.Disable();
        }

        user.BumpPermVersion();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result<IssuedApiKey>> IssueApiKeyAsync(Guid userId, string name, CancellationToken cancellationToken = default)
    {
        var user = await users.GetAsync(userId, cancellationToken);
        if (user is null || !user.IsServiceAccount)
        {
            return UserErrors.NotFound();
        }

        var id = Guid.CreateVersion7();
        var secret = generator.GenerateToken(32);
        var key = ApiKey.Issue(id, name, user.Id, hasher.Hash(secret), [], null, clock.UtcNow);
        if (key.IsFailure)
        {
            return key.Error;
        }

        keys.Add(key.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("integrations.api_key.created", "api_key", id.ToString(), After: new { key.Value.Name, user_id = user.Id, key_prefix = key.Value.KeyPrefix }),
            cancellationToken);
        await events.PublishAsync(new ApiKeyCreated(id, key.Value.Name, user.Id, key.Value.KeyPrefix), cancellationToken: cancellationToken);
        return new IssuedApiKey(id, ApiKey.FormatKey(id, secret));
    }

    /// <inheritdoc />
    public async Task<Result> RevokeApiKeyAsync(Guid keyId, CancellationToken cancellationToken = default)
    {
        var key = await keys.GetAsync(keyId, cancellationToken);
        if (key is null)
        {
            return ApiKeyErrors.NotFound();
        }

        if (key.Revoke(clock.UtcNow))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(new AuditEntry("integrations.api_key.revoked", "api_key", key.Id.ToString(), After: new { key.Name, key_prefix = key.KeyPrefix }), cancellationToken);
            await events.PublishAsync(new ApiKeyRevoked(key.Id, key.Name, key.UserId), cancellationToken: cancellationToken);
        }

        return Result.Success();
    }
}
