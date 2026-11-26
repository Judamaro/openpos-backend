// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Application.Events;
using OpenPos.Modules.Identity.Application.Services;
using OpenPos.Modules.Identity.Domain;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Identity.Application.Users;

/// <summary>A requested assignment of a role (by id or code) to a branch (null = all branches).</summary>
public sealed record RoleAssignmentInput(Guid? RoleId, string? RoleCode, Guid? BranchId);

/// <summary>Resolves requested assignments to roles and branches, rejecting unknown ones.</summary>
internal sealed class AssignmentResolver(IRoleRepository roles, IBranchDirectory branches)
{
    public async Task<Result<IReadOnlyList<RoleAssignment>>> ResolveAsync(IReadOnlyList<RoleAssignmentInput>? inputs, CancellationToken cancellationToken)
    {
        var result = new List<RoleAssignment>();
        foreach (var (input, index) in (inputs ?? []).Select((input, index) => (input, index)))
        {
            var field = $"roles[{index}]";
            Role? role = input.RoleId is { } id
                ? (await roles.GetByIdsAsync([id], cancellationToken)).FirstOrDefault()
                : !string.IsNullOrWhiteSpace(input.RoleCode) ? await roles.GetByCodeAsync(input.RoleCode.Trim().ToLowerInvariant(), cancellationToken) : null;
            if (role is null)
            {
                return Error.Validation($"{field}.role", "unknown role", "unknown_role");
            }

            if (input.BranchId is { } branchId && await branches.GetAsync(branchId, cancellationToken) is null)
            {
                return Error.Validation($"{field}.branch_id", "unknown branch", "unknown_branch");
            }

            result.Add(new RoleAssignment(role.Id, input.BranchId));
        }

        return Result<IReadOnlyList<RoleAssignment>>.Success(result.Distinct().ToList());
    }
}

/// <summary>Audit entries and events of user administration, shared by the commands.</summary>
internal sealed class UserAdministrationRecorder(IAuditLog audit, IEventBus events, IRoleRepository roles)
{
    public async Task AssignmentsChangedAsync(User user, IReadOnlyList<RoleAssignment> added, IReadOnlyList<RoleAssignment> removed, CancellationToken cancellationToken)
    {
        var codes = (await roles.GetByIdsAsync(added.Concat(removed).Select(a => a.RoleId).Distinct().ToList(), cancellationToken)).ToDictionary(r => r.Id, r => r.Code);
        foreach (var assignment in added)
        {
            await audit.RecordAsync(
                new AuditEntry("users.assignment.granted", "user", user.Id.ToString(), After: new { user.Username, role = codes.GetValueOrDefault(assignment.RoleId), branch_id = assignment.BranchId }),
                cancellationToken);
        }

        foreach (var assignment in removed)
        {
            await audit.RecordAsync(
                new AuditEntry("users.assignment.revoked", "user", user.Id.ToString(), Before: new { user.Username, role = codes.GetValueOrDefault(assignment.RoleId), branch_id = assignment.BranchId }),
                cancellationToken);
        }
    }

    public Task UserUpdatedAsync(User user, IReadOnlyList<string> fields, CancellationToken cancellationToken) =>
        events.PublishAsync(new UserUpdated(user.Id, user.Username, fields), cancellationToken: cancellationToken);
}

/// <summary>Creates a user (CFG-02). Service accounts need no password; they can only be used through API keys.</summary>
public sealed record CreateUserCommand(
    string Username,
    string FullName,
    string? Email,
    string? Password,
    string? Pin,
    bool IsServiceAccount,
    bool? MustChangePassword,
    IReadOnlyList<RoleAssignmentInput>? Roles) : ICommand<UserDto>;

public sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserCommandValidator()
    {
        RuleFor(c => c.Username).NotEmpty().MaximumLength(64);
        RuleFor(c => c.FullName).NotEmpty().MaximumLength(200);
        RuleFor(c => c.Password).MaximumLength(1024);
        RuleFor(c => c.Password).NotEmpty().When(c => !c.IsServiceAccount).WithMessage("is required");
    }
}

internal sealed class CreateUserCommandHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    PasswordPolicyService passwordPolicy,
    PinService pinService,
    AssignmentResolver assignments,
    UserAdministrationRecorder recorder,
    IPasswordHasher hasher,
    ISecureTokenGenerator generator,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<CreateUserCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(CreateUserCommand command, CancellationToken cancellationToken)
    {
        var username = User.NormalizeUsername(command.Username);
        if (username.IsFailure)
        {
            return username.Error;
        }

        if (await users.UsernameExistsAsync(username.Value, cancellationToken))
        {
            return Error.From(ErrorCodes.UsernameTaken, detail: $"The username '{username.Value}' is already in use");
        }

        if (!string.IsNullOrWhiteSpace(command.Email) && await users.EmailExistsAsync(command.Email.Trim().ToLowerInvariant(), null, cancellationToken))
        {
            return Error.Validation("email", "is already in use", "email_taken");
        }

        string password;
        if (command.IsServiceAccount && string.IsNullOrEmpty(command.Password))
        {
            password = generator.GenerateToken(32); // never shown: service accounts do not sign in with a password
        }
        else
        {
            var policy = await passwordPolicy.ValidateAsync(command.Password!, username.Value, null, cancellationToken);
            if (policy.IsFailure)
            {
                return policy.Error;
            }

            password = command.Password!;
        }

        var user = User.Create(
            username.Value,
            command.FullName,
            command.Email,
            hasher.Hash(password),
            command.IsServiceAccount,
            command.MustChangePassword ?? !command.IsServiceAccount);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var resolved = await assignments.ResolveAsync(command.Roles, cancellationToken);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var (added, _) = user.Value.ReplaceRoles(resolved.Value);

        if (!string.IsNullOrEmpty(command.Pin))
        {
            if (command.IsServiceAccount)
            {
                return Error.Validation("pin", "service accounts cannot have a PIN", "pin_not_allowed");
            }

            var pin = await pinService.ValidateAsync(command.Pin, user.Value, cancellationToken);
            if (pin.IsFailure)
            {
                return pin.Error;
            }

            user.Value.SetPin(hasher.Hash(command.Pin));
        }

        users.Add(user.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.RecordAsync(
            new AuditEntry(
                "users.user.created",
                "user",
                user.Value.Id.ToString(),
                After: new { user.Value.Username, user.Value.FullName, user.Value.Email, is_service_account = user.Value.IsServiceAccount, has_pin = user.Value.PinHash is not null }),
            cancellationToken);
        await recorder.AssignmentsChangedAsync(user.Value, added, [], cancellationToken);
        await events.PublishAsync(new UserCreated(user.Value.Id, user.Value.Username, user.Value.FullName, user.Value.IsServiceAccount), cancellationToken: cancellationToken);

        return await readModel.GetUserAsync(user.Value.Id, cancellationToken) ?? throw new InvalidOperationException("The created user could not be read back.");
    }
}

/// <summary>PATCH of a user's profile, guarded by <c>If-Match</c>. Null leaves a field unchanged; "" clears email or avatar.</summary>
public sealed record UpdateUserCommand(Guid Id, int ExpectedVersion, string? FullName, string? Email, string? AvatarUrl) : ICommand<UserDto>;

internal sealed class UpdateUserCommandHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    UserAdministrationRecorder recorder,
    IAuditLog audit) : ICommandHandler<UpdateUserCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(UpdateUserCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return Error.NotFound("User not found");
        }

        var version = user.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        if (!string.IsNullOrWhiteSpace(command.Email) && await users.EmailExistsAsync(command.Email.Trim().ToLowerInvariant(), user.Id, cancellationToken))
        {
            return Error.Validation("email", "is already in use", "email_taken");
        }

        var before = new { user.FullName, user.Email, user.AvatarUrl };
        var changed = user.ChangeProfile(command.FullName, command.Email, command.AvatarUrl);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (changed.Value.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry("users.user.updated", "user", user.Id.ToString(), Before: before, After: new { user.FullName, user.Email, user.AvatarUrl }),
                cancellationToken);
            await recorder.UserUpdatedAsync(user, changed.Value, cancellationToken);
        }

        return await readModel.GetUserAsync(user.Id, cancellationToken) ?? throw new InvalidOperationException("The user could not be read back.");
    }
}

/// <summary>Disables a user: tokens die with the sessions. Refuses to disable the last active administrator.</summary>
public sealed record DisableUserCommand(Guid Id) : ICommand<UserDto>;

internal sealed class DisableUserCommandHandler(
    IUserRepository users,
    IAdminGuard adminGuard,
    IAuthSessionRepository sessions,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit,
    IEventBus events,
    IClock clock) : ICommandHandler<DisableUserCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(DisableUserCommand command, CancellationToken cancellationToken)
    {
        await adminGuard.LockAsync(cancellationToken);
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return Error.NotFound("User not found");
        }

        if (user.IsActive && user.HasRole(SystemRoles.AdminId) && await adminGuard.CountOtherActiveAdminsAsync(user.Id, cancellationToken) == 0)
        {
            return Error.From(ErrorCodes.LastAdmin, detail: "At least one active administrator must remain");
        }

        if (!user.IsDisabled)
        {
            user.Disable();
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await sessions.RevokeAllForUserAsync(user.Id, null, clock.UtcNow, cancellationToken);
            await audit.RecordAsync(new AuditEntry("users.user.disabled", "user", user.Id.ToString(), After: new { user.Username }), cancellationToken);
            await events.PublishAsync(new UserDisabled(user.Id, user.Username), cancellationToken: cancellationToken);
        }

        return await readModel.GetUserAsync(user.Id, cancellationToken) ?? throw new InvalidOperationException("The user could not be read back.");
    }
}

public sealed record EnableUserCommand(Guid Id) : ICommand<UserDto>;

internal sealed class EnableUserCommandHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<EnableUserCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(EnableUserCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return Error.NotFound("User not found");
        }

        if (user.IsDisabled)
        {
            user.Enable();
            user.BumpPermVersion();
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(new AuditEntry("users.user.enabled", "user", user.Id.ToString(), After: new { user.Username }), cancellationToken);
            await events.PublishAsync(new UserUpdated(user.Id, user.Username, ["status"]), cancellationToken: cancellationToken);
        }

        return await readModel.GetUserAsync(user.Id, cancellationToken) ?? throw new InvalidOperationException("The user could not be read back.");
    }
}

/// <summary>Administrator resets a password: sets <c>must_change_password</c> and revokes the user's sessions. Without <c>Password</c> a temporary one is generated and returned once.</summary>
public sealed record ResetPasswordCommand(Guid Id, string? Password) : ICommand<PasswordResetDto>;

internal sealed class ResetPasswordCommandHandler(
    IUserRepository users,
    PasswordPolicyService passwordPolicy,
    IPasswordHasher hasher,
    ISecureTokenGenerator generator,
    IAuthSessionRepository sessions,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events,
    IClock clock) : ICommandHandler<ResetPasswordCommand, PasswordResetDto>
{
    public async Task<Result<PasswordResetDto>> Handle(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return Error.NotFound("User not found");
        }

        var generated = string.IsNullOrEmpty(command.Password);
        var password = generated ? generator.GenerateCode(16) : command.Password!;
        if (!generated)
        {
            var policy = await passwordPolicy.ValidateAsync(password, user.Username, null, cancellationToken);
            if (policy.IsFailure)
            {
                return policy.Error;
            }
        }

        var now = clock.UtcNow;
        user.SetPassword(hasher.Hash(password), mustChange: true, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await sessions.RevokeAllForUserAsync(user.Id, null, now, cancellationToken);
        await audit.RecordAsync(new AuditEntry("users.user.password_reset", "user", user.Id.ToString(), After: new { user.Username, generated }), cancellationToken);
        await events.PublishAsync(new PasswordChanged(user.Id, user.Username, ByAdministrator: true), cancellationToken: cancellationToken);
        return new PasswordResetDto(user.Id, generated ? password : null);
    }
}

/// <summary>Sets the user's PIN (4 to 6 digits, not trivial, not used by another user of the branch) or clears it when <c>Pin</c> is null.</summary>
public sealed record ResetPinCommand(Guid Id, string? Pin) : ICommand<UserDto>;

internal sealed class ResetPinCommandHandler(
    IUserRepository users,
    PinService pinService,
    IPasswordHasher hasher,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit) : ICommandHandler<ResetPinCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(ResetPinCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return Error.NotFound("User not found");
        }

        if (command.Pin is null)
        {
            user.ClearPin();
        }
        else
        {
            if (user.IsServiceAccount)
            {
                return Error.Validation("pin", "service accounts cannot have a PIN", "pin_not_allowed");
            }

            var pin = await pinService.ValidateAsync(command.Pin, user, cancellationToken);
            if (pin.IsFailure)
            {
                return pin.Error;
            }

            user.SetPin(hasher.Hash(command.Pin));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("users.user.pin_reset", "user", user.Id.ToString(), After: new { user.Username, has_pin = command.Pin is not null }), cancellationToken);
        return await readModel.GetUserAsync(user.Id, cancellationToken) ?? throw new InvalidOperationException("The user could not be read back.");
    }
}

/// <summary>Administrator unlock (SEG-03 RN-3).</summary>
public sealed record UnlockUserCommand(Guid Id) : ICommand<UserDto>;

internal sealed class UnlockUserCommandHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit,
    IClock clock) : ICommandHandler<UnlockUserCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(UnlockUserCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return Error.NotFound("User not found");
        }

        user.Unlock(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("users.user.unlocked", "user", user.Id.ToString(), After: new { user.Username }), cancellationToken);
        return await readModel.GetUserAsync(user.Id, cancellationToken) ?? throw new InvalidOperationException("The user could not be read back.");
    }
}

/// <summary>Replaces the role assignments of a user. Bumps <c>perm_version</c>; refuses to remove the admin role from the last active administrator.</summary>
public sealed record SetUserRolesCommand(Guid Id, IReadOnlyList<RoleAssignmentInput> Roles) : ICommand<UserDto>;

internal sealed class SetUserRolesCommandHandler(
    IUserRepository users,
    IAdminGuard adminGuard,
    AssignmentResolver assignments,
    UserAdministrationRecorder recorder,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IEventBus events) : ICommandHandler<SetUserRolesCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(SetUserRolesCommand command, CancellationToken cancellationToken)
    {
        await adminGuard.LockAsync(cancellationToken);
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return Error.NotFound("User not found");
        }

        var resolved = await assignments.ResolveAsync(command.Roles, cancellationToken);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var staysAdmin = resolved.Value.Any(a => a.RoleId == SystemRoles.AdminId);
        if (user.IsActive && user.HasRole(SystemRoles.AdminId) && !staysAdmin && await adminGuard.CountOtherActiveAdminsAsync(user.Id, cancellationToken) == 0)
        {
            return Error.From(ErrorCodes.LastAdmin, detail: "At least one active administrator must remain");
        }

        var (added, removed) = user.ReplaceRoles(resolved.Value);
        if (added.Count > 0 || removed.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await recorder.AssignmentsChangedAsync(user, added, removed, cancellationToken);
            await events.PublishAsync(new UserUpdated(user.Id, user.Username, ["roles"]), cancellationToken: cancellationToken);
        }

        return await readModel.GetUserAsync(user.Id, cancellationToken) ?? throw new InvalidOperationException("The user could not be read back.");
    }
}

/// <summary>Self-service password change (SEG-03): verifies the current password and applies the policy. Other sessions are revoked.</summary>
public sealed record ChangeOwnPasswordCommand(string Current, string New) : ICommand;

public sealed class ChangeOwnPasswordCommandValidator : AbstractValidator<ChangeOwnPasswordCommand>
{
    public ChangeOwnPasswordCommandValidator()
    {
        RuleFor(c => c.Current).NotEmpty().MaximumLength(1024);
        RuleFor(c => c.New).NotEmpty().MaximumLength(1024);
    }
}

internal sealed class ChangeOwnPasswordCommandHandler(
    IUserRepository users,
    PasswordPolicyService passwordPolicy,
    IPasswordHasher hasher,
    IAuthSessionRepository sessions,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events,
    ICurrentActor actor,
    IClock clock) : ICommandHandler<ChangeOwnPasswordCommand>
{
    public async Task<Result> Handle(ChangeOwnPasswordCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId || await users.GetAsync(userId, cancellationToken) is not { } user)
        {
            return Error.From(ErrorCodes.Unauthenticated);
        }

        if (user.IsServiceAccount || !hasher.Verify(command.Current, user.PasswordHash))
        {
            return Error.From(ErrorCodes.InvalidCredentials, detail: "The current password is not correct");
        }

        var policy = await passwordPolicy.ValidateAsync(command.New, user.Username, null, cancellationToken);
        if (policy.IsFailure)
        {
            return policy.Error;
        }

        var now = clock.UtcNow;
        user.SetPassword(hasher.Hash(command.New), mustChange: false, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await sessions.RevokeAllForUserAsync(user.Id, actor.SessionId, now, cancellationToken);
        await audit.RecordAsync(new AuditEntry("auth.password.changed", "user", user.Id.ToString(), After: new { user.Username }), cancellationToken);
        await events.PublishAsync(new PasswordChanged(user.Id, user.Username, ByAdministrator: false), cancellationToken: cancellationToken);
        return Result.Success();
    }
}
