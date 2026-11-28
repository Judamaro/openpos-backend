// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.ApiKeys;

/// <summary>Lists the API keys, optionally those of one service account.</summary>
/// <param name="UserId">Restricts the list to one service account, or null for all.</param>
public sealed record ListApiKeysQuery(Guid? UserId) : IQuery<IReadOnlyList<ApiKeyDto>>;

/// <summary>Gets one API key.</summary>
/// <param name="Id">The key identifier.</param>
public sealed record GetApiKeyQuery(Guid Id) : IQuery<ApiKeyDto>;

/// <summary>Handlers of the API key queries.</summary>
/// <param name="keys">The API key repository.</param>
internal sealed class ApiKeyQueryHandlers(IApiKeyRepository keys) :
    IQueryHandler<ListApiKeysQuery, IReadOnlyList<ApiKeyDto>>,
    IQueryHandler<GetApiKeyQuery, ApiKeyDto>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ApiKeyDto>>> Handle(ListApiKeysQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ApiKeyDto>>.Success((await keys.ListAsync(query.UserId, cancellationToken)).Select(ApiKeyDto.From).ToList());

    /// <inheritdoc />
    public async Task<Result<ApiKeyDto>> Handle(GetApiKeyQuery query, CancellationToken cancellationToken) =>
        await keys.GetAsync(query.Id, cancellationToken) is { } key ? ApiKeyDto.From(key) : ApiKeyErrors.NotFound();
}

/// <summary>Creates an API key for a service account. The full key is returned once; only the hash of the secret is stored (API-01 RN-2).</summary>
/// <param name="Name">The display name of the key.</param>
/// <param name="UserId">The service account that owns the key.</param>
/// <param name="Scopes">The permission codes the key is restricted to, or null for no restriction.</param>
/// <param name="ExpiresAt">The expiry, or null.</param>
[Audited(PermissionCodes.IntegrationsApiKeysManage)]
public sealed record CreateApiKeyCommand(string Name, Guid UserId, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt) : ICommand<CreatedApiKeyDto>;

/// <summary>Handles <see cref="CreateApiKeyCommand" />.</summary>
/// <param name="keys">The API key repository.</param>
/// <param name="users">The user repository.</param>
/// <param name="roles">The role repository, used to validate the scopes.</param>
/// <param name="generator">Generates the secret.</param>
/// <param name="hasher">Hashes the secret.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="clock">The clock.</param>
internal sealed class CreateApiKeyCommandHandler(
    IApiKeyRepository keys,
    IUserRepository users,
    IRoleRepository roles,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events,
    IClock clock) : ICommandHandler<CreateApiKeyCommand, CreatedApiKeyDto>
{
    /// <inheritdoc />
    public async Task<Result<CreatedApiKeyDto>> Handle(CreateApiKeyCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.UserId, cancellationToken);
        if (user is null || user.IsDisabled)
        {
            return ApiKeyErrors.UnknownUser();
        }

        if (!user.IsServiceAccount)
        {
            return ApiKeyErrors.OwnerNotServiceAccount();
        }

        var scopes = command.Scopes ?? [];
        var unknown = await roles.GetUnknownPermissionCodesAsync(scopes, cancellationToken);
        if (unknown.Count > 0)
        {
            return RoleErrors.UnknownPermissions("scopes", unknown);
        }

        var id = Guid.CreateVersion7();
        var secret = generator.GenerateToken(32);
        var key = ApiKey.Issue(id, command.Name, user.Id, hasher.Hash(secret), scopes, command.ExpiresAt, clock.UtcNow);
        if (key.IsFailure)
        {
            return key.Error;
        }

        keys.Add(key.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "integrations.api_key.created",
                "api_key",
                id.ToString(),
                After: new { key.Value.Name, user_id = user.Id, key_prefix = key.Value.KeyPrefix, scopes = key.Value.Scopes, expires_at = key.Value.ExpiresAt }),
            cancellationToken);
        await events.PublishAsync(new ApiKeyCreated(id, key.Value.Name, user.Id, key.Value.KeyPrefix), cancellationToken: cancellationToken);
        return new CreatedApiKeyDto(ApiKeyDto.From(key.Value), ApiKey.FormatKey(id, secret), key.Value.Version);
    }
}

/// <summary>PATCH of an API key (name, scopes, expiry), guarded by <c>If-Match</c>.</summary>
/// <param name="Id">The key identifier.</param>
/// <param name="ExpectedVersion">The version the client last saw.</param>
/// <param name="Name">The new name, or null to keep it.</param>
/// <param name="Scopes">The new scopes, or null to keep them.</param>
/// <param name="ExpiresAt">The new expiry, or null to keep it.</param>
/// <param name="ClearExpiry">Whether to remove the expiry.</param>
[Audited(PermissionCodes.IntegrationsApiKeysManage)]
public sealed record UpdateApiKeyCommand(Guid Id, int ExpectedVersion, string? Name, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt, bool ClearExpiry) : ICommand<ApiKeyDto>;

/// <summary>Handles <see cref="UpdateApiKeyCommand" />.</summary>
/// <param name="keys">The API key repository.</param>
/// <param name="roles">The role repository, used to validate the scopes.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="audit">The audit log.</param>
/// <param name="clock">The clock.</param>
internal sealed class UpdateApiKeyCommandHandler(
    IApiKeyRepository keys,
    IRoleRepository roles,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IClock clock) : ICommandHandler<UpdateApiKeyCommand, ApiKeyDto>
{
    /// <inheritdoc />
    public async Task<Result<ApiKeyDto>> Handle(UpdateApiKeyCommand command, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(command.Id, cancellationToken);
        if (key is null)
        {
            return ApiKeyErrors.NotFound();
        }

        var version = key.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        if (command.Scopes is not null)
        {
            var unknown = await roles.GetUnknownPermissionCodesAsync(command.Scopes, cancellationToken);
            if (unknown.Count > 0)
            {
                return RoleErrors.UnknownPermissions("scopes", unknown);
            }
        }

        var before = ApiKeyDto.From(key);
        var result = key.Update(command.Name, command.Scopes, command.ExpiresAt, command.ClearExpiry, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("integrations.api_key.updated", "api_key", key.Id.ToString(), Before: before, After: ApiKeyDto.From(key)), cancellationToken);
        return ApiKeyDto.From(key);
    }
}

/// <summary>Revokes an API key (idempotent).</summary>
/// <param name="Id">The key identifier.</param>
[Audited(PermissionCodes.IntegrationsApiKeysManage)]
public sealed record RevokeApiKeyCommand(Guid Id) : ICommand<ApiKeyDto>;

/// <summary>Handles <see cref="RevokeApiKeyCommand" />.</summary>
/// <param name="keys">The API key repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="clock">The clock.</param>
internal sealed class RevokeApiKeyCommandHandler(
    IApiKeyRepository keys,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events,
    IClock clock) : ICommandHandler<RevokeApiKeyCommand, ApiKeyDto>
{
    /// <inheritdoc />
    public async Task<Result<ApiKeyDto>> Handle(RevokeApiKeyCommand command, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(command.Id, cancellationToken);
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

        return ApiKeyDto.From(key);
    }
}
