// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Roles;

/// <summary>Lists every role.</summary>
public sealed record ListRolesQuery : IQuery<IReadOnlyList<RoleDto>>;

/// <summary>Gets one role.</summary>
/// <param name="Id">The role identifier.</param>
public sealed record GetRoleQuery(Guid Id) : IQuery<RoleDto>;

/// <summary>Lists the permission catalog.</summary>
public sealed record ListPermissionsQuery : IQuery<IReadOnlyList<PermissionDto>>;

/// <summary>Handlers of the role queries.</summary>
/// <param name="readModel">The read model.</param>
internal sealed class RoleQueryHandlers(IIdentityReadModel readModel) :
    IQueryHandler<ListRolesQuery, IReadOnlyList<RoleDto>>,
    IQueryHandler<GetRoleQuery, RoleDto>,
    IQueryHandler<ListPermissionsQuery, IReadOnlyList<PermissionDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RoleDto>>> Handle(ListRolesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<RoleDto>>.Success(await readModel.ListRolesAsync(cancellationToken));

    /// <inheritdoc />
    public async Task<Result<RoleDto>> Handle(GetRoleQuery query, CancellationToken cancellationToken) =>
        await readModel.GetRoleAsync(query.Id, cancellationToken) is { } role ? role : RoleErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<PermissionDto>>> Handle(ListPermissionsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PermissionDto>>.Success(await readModel.ListPermissionsAsync(cancellationToken));
}

/// <summary>Creates a role, or clones an existing one when <c>CloneFrom</c> (id or code) is given (CFG-02 RN-2).</summary>
/// <param name="Code">The code of the new role.</param>
/// <param name="Name">The display name; optional when cloning.</param>
/// <param name="Limits">The numeric limits, or null for the defaults.</param>
/// <param name="Permissions">The permission codes to grant; ignored when cloning.</param>
/// <param name="CloneFrom">The identifier or code of the role to clone, or null.</param>
public sealed record CreateRoleCommand(string Code, string? Name, RoleLimitValues? Limits, IReadOnlyList<string>? Permissions, string? CloneFrom) : ICommand<RoleDto>;

/// <summary>Validates <see cref="CreateRoleCommand" />.</summary>
internal sealed class CreateRoleCommandValidator : AbstractValidator<CreateRoleCommand>
{
    /// <summary>Initializes a new instance of the <see cref="CreateRoleCommandValidator" /> class.</summary>
    public CreateRoleCommandValidator()
    {
        RuleFor(command => command.Code).NotEmpty().MaximumLength(40);
        RuleFor(command => command.Name).NotEmpty().When(command => string.IsNullOrWhiteSpace(command.CloneFrom)).WithMessage("is required");
    }
}

/// <summary>Handles <see cref="CreateRoleCommand" />.</summary>
/// <param name="roles">The role repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the created role back.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class CreateRoleCommandHandler(
    IRoleRepository roles,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<CreateRoleCommand, RoleDto>
{
    /// <inheritdoc />
    public async Task<Result<RoleDto>> Handle(CreateRoleCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim().ToLowerInvariant();
        if (await roles.GetByCodeAsync(code, cancellationToken) is not null)
        {
            return RoleErrors.CodeTaken();
        }

        Result<Role> role;
        if (!string.IsNullOrWhiteSpace(command.CloneFrom))
        {
            var source = Guid.TryParse(command.CloneFrom, out var id)
                ? (await roles.GetByIdsAsync([id], cancellationToken)).FirstOrDefault()
                : await roles.GetByCodeAsync(command.CloneFrom.Trim().ToLowerInvariant(), cancellationToken);
            if (source is null)
            {
                return RoleErrors.UnknownCloneSource();
            }

            role = source.Clone(code, command.Name);
            if (role.IsSuccess && command.Limits is { } limits)
            {
                var limitResult = role.Value.SetLimits(limits);
                if (limitResult.IsFailure)
                {
                    return limitResult.Error;
                }
            }
        }
        else
        {
            var permissions = command.Permissions ?? [];
            var unknown = await roles.GetUnknownPermissionCodesAsync(permissions, cancellationToken);
            if (unknown.Count > 0)
            {
                return RoleErrors.UnknownPermissions("permissions", unknown);
            }

            role = Role.Create(code, command.Name!, command.Limits ?? RoleLimitValues.Unlimited, permissions);
        }

        if (role.IsFailure)
        {
            return role.Error;
        }

        roles.Add(role.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "users.role.created",
                "role",
                role.Value.Id.ToString(),
                After: new { role.Value.Code, role.Value.Name, limits = role.Value.Limits, permissions = role.Value.PermissionCodes.Order().ToList(), clone_from = command.CloneFrom }),
            cancellationToken);
        await events.PublishAsync(
            new RoleUpdated(role.Value.Id, role.Value.Code, command.CloneFrom is null ? "created" : "cloned", role.Value.PermissionCodes.Order().ToList(), [], false),
            cancellationToken: cancellationToken);
        return await readModel.GetRoleAsync(role.Value.Id, cancellationToken) ?? throw new InvalidOperationException("The role could not be read back.");
    }
}

/// <summary>PATCH of a role (guarded by <c>If-Match</c>): name, limits and the complete permission set. Every user holding the role gets a new <c>perm_version</c>.</summary>
/// <param name="Id">The role identifier.</param>
/// <param name="ExpectedVersion">The version the client last saw.</param>
/// <param name="Name">The new name, or null to keep it.</param>
/// <param name="Limits">The new limits, or null to keep them.</param>
/// <param name="Permissions">The complete new permission set, or null to keep it.</param>
public sealed record UpdateRoleCommand(Guid Id, int ExpectedVersion, string? Name, RoleLimitValues? Limits, IReadOnlyList<string>? Permissions) : ICommand<RoleDto>;

/// <summary>Handles <see cref="UpdateRoleCommand" />.</summary>
/// <param name="roles">The role repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the updated role back.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class UpdateRoleCommandHandler(
    IRoleRepository roles,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<UpdateRoleCommand, RoleDto>
{
    /// <inheritdoc />
    public async Task<Result<RoleDto>> Handle(UpdateRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(command.Id, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound();
        }

        var editable = role.EnsureEditable();
        if (editable.IsFailure)
        {
            return editable.Error;
        }

        var version = role.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = new { role.Name, limits = role.Limits, permissions = role.PermissionCodes.Order().ToList() };
        if (command.Name is not null)
        {
            var renamed = role.Rename(command.Name);
            if (renamed.IsFailure)
            {
                return renamed.Error;
            }
        }

        var limitsChanged = false;
        if (command.Limits is { } limits && limits != role.Limits)
        {
            var result = role.SetLimits(limits);
            if (result.IsFailure)
            {
                return result.Error;
            }

            limitsChanged = true;
        }

        IReadOnlyList<string> added = [];
        IReadOnlyList<string> removed = [];
        if (command.Permissions is not null)
        {
            var unknown = await roles.GetUnknownPermissionCodesAsync(command.Permissions, cancellationToken);
            if (unknown.Count > 0)
            {
                return RoleErrors.UnknownPermissions("permissions", unknown);
            }

            (added, removed) = role.ReplacePermissions(command.Permissions);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (added.Count > 0 || removed.Count > 0 || limitsChanged)
        {
            await roles.BumpPermVersionForRoleAsync(role.Id, cancellationToken);
        }

        await audit.RecordAsync(
            new AuditEntry(
                "users.role.updated",
                "role",
                role.Id.ToString(),
                Before: before,
                After: new { role.Name, limits = role.Limits, permissions = role.PermissionCodes.Order().ToList() }),
            cancellationToken);
        await events.PublishAsync(new RoleUpdated(role.Id, role.Code, "updated", added, removed, limitsChanged), cancellationToken: cancellationToken);
        return await readModel.GetRoleAsync(role.Id, cancellationToken) ?? throw new InvalidOperationException("The role could not be read back.");
    }
}

/// <summary>Deletes a custom role (system roles cannot be deleted). Its assignments disappear and the affected users get a new <c>perm_version</c>.</summary>
/// <param name="Id">The role identifier.</param>
public sealed record DeleteRoleCommand(Guid Id) : ICommand;

/// <summary>Handles <see cref="DeleteRoleCommand" />.</summary>
/// <param name="roles">The role repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class DeleteRoleCommandHandler(
    IRoleRepository roles,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<DeleteRoleCommand>
{
    /// <inheritdoc />
    public async Task<Result> Handle(DeleteRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(command.Id, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound();
        }

        var deletable = role.EnsureDeletable();
        if (deletable.IsFailure)
        {
            return deletable.Error;
        }

        await roles.BumpPermVersionForRoleAsync(role.Id, cancellationToken);
        roles.Remove(role);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("users.role.deleted", "role", role.Id.ToString(), Before: new { role.Code, role.Name }), cancellationToken);
        await events.PublishAsync(new RoleUpdated(role.Id, role.Code, "deleted", [], role.PermissionCodes.Order().ToList(), false), cancellationToken: cancellationToken);
        return Result.Success();
    }
}
