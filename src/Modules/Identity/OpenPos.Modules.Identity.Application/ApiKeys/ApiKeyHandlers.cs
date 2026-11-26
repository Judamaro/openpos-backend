// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Application.Events;
using OpenPos.Modules.Identity.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Identity.Application.ApiKeys;

public sealed record ListApiKeysQuery(Guid? UserId) : IQuery<IReadOnlyList<ApiKeyDto>>;

public sealed record GetApiKeyQuery(Guid Id) : IQuery<ApiKeyDto>;

internal sealed class ApiKeyQueryHandlers(IApiKeyRepository keys) :
    IQueryHandler<ListApiKeysQuery, IReadOnlyList<ApiKeyDto>>,
    IQueryHandler<GetApiKeyQuery, ApiKeyDto>
{
    public async Task<Result<IReadOnlyList<ApiKeyDto>>> Handle(ListApiKeysQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ApiKeyDto>>.Success((await keys.ListAsync(query.UserId, cancellationToken)).Select(ApiKeyDto.From).ToList());

    public async Task<Result<ApiKeyDto>> Handle(GetApiKeyQuery query, CancellationToken cancellationToken) =>
        await keys.GetAsync(query.Id, cancellationToken) is { } key ? ApiKeyDto.From(key) : Error.NotFound("API key not found");
}

/// <summary>Creates an API key for a service account. The full key is returned once; only the hash of the secret is stored (API-01 RN-2).</summary>
[Audited(PermissionCodes.IntegrationsApiKeysManage)]
public sealed record CreateApiKeyCommand(string Name, Guid UserId, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt) : ICommand<CreatedApiKeyDto>;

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
    public async Task<Result<CreatedApiKeyDto>> Handle(CreateApiKeyCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.UserId, cancellationToken);
        if (user is null || user.IsDisabled)
        {
            return Error.Validation("user_id", "must be an existing active user", "unknown_user");
        }

        if (!user.IsServiceAccount)
        {
            return Error.Validation("user_id", "API keys belong to service accounts; create the user with is_service_account", "not_service_account");
        }

        var scopes = command.Scopes ?? [];
        var unknown = await roles.GetUnknownPermissionCodesAsync(scopes, cancellationToken);
        if (unknown.Count > 0)
        {
            return Error.Validation("scopes", $"unknown permissions: {string.Join(", ", unknown)}", "unknown_permission");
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
[Audited(PermissionCodes.IntegrationsApiKeysManage)]
public sealed record UpdateApiKeyCommand(Guid Id, int ExpectedVersion, string? Name, IReadOnlyList<string>? Scopes, DateTimeOffset? ExpiresAt, bool ClearExpiry) : ICommand<ApiKeyDto>;

internal sealed class UpdateApiKeyCommandHandler(
    IApiKeyRepository keys,
    IRoleRepository roles,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IClock clock) : ICommandHandler<UpdateApiKeyCommand, ApiKeyDto>
{
    public async Task<Result<ApiKeyDto>> Handle(UpdateApiKeyCommand command, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(command.Id, cancellationToken);
        if (key is null)
        {
            return Error.NotFound("API key not found");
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
                return Error.Validation("scopes", $"unknown permissions: {string.Join(", ", unknown)}", "unknown_permission");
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

[Audited(PermissionCodes.IntegrationsApiKeysManage)]
public sealed record RevokeApiKeyCommand(Guid Id) : ICommand<ApiKeyDto>;

internal sealed class RevokeApiKeyCommandHandler(
    IApiKeyRepository keys,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events,
    IClock clock) : ICommandHandler<RevokeApiKeyCommand, ApiKeyDto>
{
    public async Task<Result<ApiKeyDto>> Handle(RevokeApiKeyCommand command, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(command.Id, cancellationToken);
        if (key is null)
        {
            return Error.NotFound("API key not found");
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
