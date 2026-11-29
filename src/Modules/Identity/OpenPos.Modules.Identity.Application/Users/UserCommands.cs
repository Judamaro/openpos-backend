// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Users;

/// <summary>A requested assignment of a role (by id or code) to a branch (null = all branches).</summary>
/// <param name="RoleId">The role identifier, or null when <paramref name="RoleCode" /> is given.</param>
/// <param name="RoleCode">The role code, or null when <paramref name="RoleId" /> is given.</param>
/// <param name="BranchId">The branch, or null for all branches.</param>
public sealed record RoleAssignmentInput(Guid? RoleId, string? RoleCode, Guid? BranchId);

/// <summary>Resolves requested assignments to roles and branches, rejecting unknown ones.</summary>
/// <param name="roles">The role repository.</param>
/// <param name="branches">Resolves branches.</param>
internal sealed class AssignmentResolver(IRoleRepository roles, IBranchDirectory branches)
{
    /// <summary>Resolves the requested assignments.</summary>
    /// <param name="inputs">The requested assignments, or null for none.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The distinct assignments, or a validation error on the first unknown role or branch.</returns>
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
                return UserErrors.UnknownRole(field);
            }

            if (input.BranchId is { } branchId && await branches.GetAsync(branchId, cancellationToken) is null)
            {
                return UserErrors.UnknownBranch($"{field}.branch_id");
            }

            result.Add(new RoleAssignment(role.Id, input.BranchId));
        }

        return Result<IReadOnlyList<RoleAssignment>>.Success(result.Distinct().ToList());
    }
}

/// <summary>Audit entries and events of user administration, shared by the commands.</summary>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="roles">The role repository, used to name the roles in the audit entries.</param>
internal sealed class UserAdministrationRecorder(IAuditLog audit, IEventBus events, IRoleRepository roles)
{
    /// <summary>Audits the assignments that were granted and revoked.</summary>
    /// <param name="user">The user whose assignments changed.</param>
    /// <param name="added">The assignments that were granted.</param>
    /// <param name="removed">The assignments that were revoked.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the entries were recorded.</returns>
    public async Task AssignmentsChangedAsync(User user, IReadOnlyList<RoleAssignment> added, IReadOnlyList<RoleAssignment> removed, CancellationToken cancellationToken)
    {
        var codes = (await roles.GetByIdsAsync(added.Concat(removed).Select(assignment => assignment.RoleId).Distinct().ToList(), cancellationToken)).ToDictionary(role => role.Id, role => role.Code);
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

    /// <summary>Publishes <c>user.updated</c>.</summary>
    /// <param name="user">The updated user.</param>
    /// <param name="fields">The names of the fields that changed.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the event was published.</returns>
    public Task UserUpdatedAsync(User user, IReadOnlyList<string> fields, CancellationToken cancellationToken) =>
        events.PublishAsync(new UserUpdated(user.Id, user.Username, fields), cancellationToken: cancellationToken);
}

/// <summary>Creates a user (CFG-02). Service accounts need no password; they can only be used through API keys.</summary>
/// <param name="Username">The username.</param>
/// <param name="FullName">The full name.</param>
/// <param name="Email">The email address, or null.</param>
/// <param name="Password">The initial password; optional for service accounts.</param>
/// <param name="Pin">The optional PIN.</param>
/// <param name="IsServiceAccount">Whether the user is a service account.</param>
/// <param name="MustChangePassword">Whether the user must change the password at the first login; defaults to true for people.</param>
/// <param name="Roles">The initial role assignments.</param>
public sealed record CreateUserCommand(
    string Username,
    string FullName,
    string? Email,
    string? Password,
    string? Pin,
    bool IsServiceAccount,
    bool? MustChangePassword,
    IReadOnlyList<RoleAssignmentInput>? Roles) : ICommand<UserDto>;

/// <summary>Validates <see cref="CreateUserCommand" />.</summary>
internal sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    /// <summary>Initializes a new instance of the <see cref="CreateUserCommandValidator" /> class.</summary>
    public CreateUserCommandValidator()
    {
        RuleFor(command => command.Username).NotEmpty().MaximumLength(64);
        RuleFor(command => command.FullName).NotEmpty().MaximumLength(200);
        RuleFor(command => command.Password).MaximumLength(1024);
        RuleFor(command => command.Password).NotEmpty().When(command => !command.IsServiceAccount).WithMessage("is required");
    }
}

/// <summary>Handles <see cref="CreateUserCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the created user back.</param>
/// <param name="passwordPolicy">Applies the password policy.</param>
/// <param name="pinService">Validates the PIN.</param>
/// <param name="assignments">Resolves the requested assignments.</param>
/// <param name="recorder">Audits the assignments and publishes events.</param>
/// <param name="hasher">Hashes the password and PIN.</param>
/// <param name="generator">Generates the password of service accounts.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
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
    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(CreateUserCommand command, CancellationToken cancellationToken)
    {
        var username = User.NormalizeUsername(command.Username);
        if (username.IsFailure)
        {
            return username.Error;
        }

        if (await users.UsernameExistsAsync(username.Value, cancellationToken))
        {
            return UserErrors.UsernameTaken(username.Value);
        }

        if (!string.IsNullOrWhiteSpace(command.Email) && await users.EmailExistsAsync(command.Email.Trim().ToLowerInvariant(), null, cancellationToken))
        {
            return UserErrors.EmailTaken();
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
                return UserErrors.ServiceAccountCannotHavePin();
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
/// <param name="Id">The user identifier.</param>
/// <param name="ExpectedVersion">The version the client last saw.</param>
/// <param name="FullName">The new full name, or null to keep it.</param>
/// <param name="Email">The new email, or null to keep it.</param>
/// <param name="AvatarUrl">The new avatar URL, or null to keep it.</param>
public sealed record UpdateUserCommand(Guid Id, int ExpectedVersion, string? FullName, string? Email, string? AvatarUrl) : ICommand<UserDto>;

/// <summary>Handles <see cref="UpdateUserCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the updated user back.</param>
/// <param name="recorder">Publishes <c>user.updated</c>.</param>
/// <param name="audit">The audit log.</param>
internal sealed class UpdateUserCommandHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    UserAdministrationRecorder recorder,
    IAuditLog audit) : ICommandHandler<UpdateUserCommand, UserDto>
{
    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(UpdateUserCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return UserErrors.NotFound();
        }

        var version = user.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        if (!string.IsNullOrWhiteSpace(command.Email) && await users.EmailExistsAsync(command.Email.Trim().ToLowerInvariant(), user.Id, cancellationToken))
        {
            return UserErrors.EmailTaken();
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
/// <param name="Id">The user identifier.</param>
public sealed record DisableUserCommand(Guid Id) : ICommand<UserDto>;

/// <summary>Handles <see cref="DisableUserCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="adminGuard">Protects the last administrator.</param>
/// <param name="sessions">Revokes the sessions of the user.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the user back.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="clock">The clock.</param>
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
    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(DisableUserCommand command, CancellationToken cancellationToken)
    {
        await adminGuard.LockAsync(cancellationToken);
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return UserErrors.NotFound();
        }

        if (user.IsActive && user.HasRole(SystemRoles.AdminId) && await adminGuard.CountOtherActiveAdminsAsync(user.Id, cancellationToken) == 0)
        {
            return UserErrors.LastAdmin();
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

/// <summary>Re-enables a disabled user.</summary>
/// <param name="Id">The user identifier.</param>
public sealed record EnableUserCommand(Guid Id) : ICommand<UserDto>;

/// <summary>Handles <see cref="EnableUserCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the user back.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class EnableUserCommandHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<EnableUserCommand, UserDto>
{
    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(EnableUserCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return UserErrors.NotFound();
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
/// <param name="Id">The user identifier.</param>
/// <param name="Password">The new password, or null to generate a temporary one.</param>
public sealed record ResetPasswordCommand(Guid Id, string? Password) : ICommand<PasswordResetDto>;

/// <summary>Handles <see cref="ResetPasswordCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="passwordPolicy">Applies the password policy.</param>
/// <param name="hasher">Hashes the password.</param>
/// <param name="generator">Generates the temporary password.</param>
/// <param name="sessions">Revokes the sessions of the user.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="clock">The clock.</param>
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
    /// <inheritdoc />
    public async Task<Result<PasswordResetDto>> Handle(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return UserErrors.NotFound();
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
/// <param name="Id">The user identifier.</param>
/// <param name="Pin">The new PIN, or null to clear it.</param>
public sealed record ResetPinCommand(Guid Id, string? Pin) : ICommand<UserDto>;

/// <summary>Handles <see cref="ResetPinCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="pinService">Validates the PIN.</param>
/// <param name="hasher">Hashes the PIN.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the user back.</param>
/// <param name="audit">The audit log.</param>
internal sealed class ResetPinCommandHandler(
    IUserRepository users,
    PinService pinService,
    IPasswordHasher hasher,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit) : ICommandHandler<ResetPinCommand, UserDto>
{
    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(ResetPinCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return UserErrors.NotFound();
        }

        if (command.Pin is null)
        {
            user.ClearPin();
        }
        else
        {
            if (user.IsServiceAccount)
            {
                return UserErrors.ServiceAccountCannotHavePin();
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
/// <param name="Id">The user identifier.</param>
public sealed record UnlockUserCommand(Guid Id) : ICommand<UserDto>;

/// <summary>Handles <see cref="UnlockUserCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the user back.</param>
/// <param name="audit">The audit log.</param>
/// <param name="clock">The clock.</param>
internal sealed class UnlockUserCommandHandler(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IAuditLog audit,
    IClock clock) : ICommandHandler<UnlockUserCommand, UserDto>
{
    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(UnlockUserCommand command, CancellationToken cancellationToken)
    {
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return UserErrors.NotFound();
        }

        user.Unlock(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("users.user.unlocked", "user", user.Id.ToString(), After: new { user.Username }), cancellationToken);
        return await readModel.GetUserAsync(user.Id, cancellationToken) ?? throw new InvalidOperationException("The user could not be read back.");
    }
}

/// <summary>Replaces the role assignments of a user. Bumps <c>perm_version</c>; refuses to remove the admin role from the last active administrator.</summary>
/// <param name="Id">The user identifier.</param>
/// <param name="ExpectedVersion">The user version the client last saw (<c>If-Match</c>).</param>
/// <param name="Roles">The complete new set of role assignments.</param>
public sealed record SetUserRolesCommand(Guid Id, int ExpectedVersion, IReadOnlyList<RoleAssignmentInput> Roles) : ICommand<UserDto>;

/// <summary>Handles <see cref="SetUserRolesCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="adminGuard">Protects the last administrator.</param>
/// <param name="assignments">Resolves the requested assignments.</param>
/// <param name="recorder">Audits the assignments and publishes events.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="readModel">Reads the user back.</param>
/// <param name="events">The event bus.</param>
internal sealed class SetUserRolesCommandHandler(
    IUserRepository users,
    IAdminGuard adminGuard,
    AssignmentResolver assignments,
    UserAdministrationRecorder recorder,
    IIdentityUnitOfWork unitOfWork,
    IIdentityReadModel readModel,
    IEventBus events) : ICommandHandler<SetUserRolesCommand, UserDto>
{
    /// <inheritdoc />
    public async Task<Result<UserDto>> Handle(SetUserRolesCommand command, CancellationToken cancellationToken)
    {
        await adminGuard.LockAsync(cancellationToken);
        var user = await users.GetAsync(command.Id, cancellationToken);
        if (user is null)
        {
            return UserErrors.NotFound();
        }

        var version = user.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var resolved = await assignments.ResolveAsync(command.Roles, cancellationToken);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var staysAdmin = resolved.Value.Any(assignment => assignment.RoleId == SystemRoles.AdminId);
        if (user.IsActive && user.HasRole(SystemRoles.AdminId) && !staysAdmin && await adminGuard.CountOtherActiveAdminsAsync(user.Id, cancellationToken) == 0)
        {
            return UserErrors.LastAdmin();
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
/// <param name="Current">The current password.</param>
/// <param name="New">The new password.</param>
public sealed record ChangeOwnPasswordCommand(string Current, string New) : ICommand;

/// <summary>Validates <see cref="ChangeOwnPasswordCommand" />.</summary>
internal sealed class ChangeOwnPasswordCommandValidator : AbstractValidator<ChangeOwnPasswordCommand>
{
    /// <summary>Initializes a new instance of the <see cref="ChangeOwnPasswordCommandValidator" /> class.</summary>
    public ChangeOwnPasswordCommandValidator()
    {
        RuleFor(command => command.Current).NotEmpty().MaximumLength(1024);
        RuleFor(command => command.New).NotEmpty().MaximumLength(1024);
    }
}

/// <summary>Handles <see cref="ChangeOwnPasswordCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="passwordPolicy">Applies the password policy.</param>
/// <param name="hasher">Verifies and hashes passwords.</param>
/// <param name="sessions">Revokes the other sessions of the user.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="actor">The current actor.</param>
/// <param name="clock">The clock.</param>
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
    /// <inheritdoc />
    public async Task<Result> Handle(ChangeOwnPasswordCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId || await users.GetAsync(userId, cancellationToken) is not { } user)
        {
            return AuthErrors.Unauthenticated();
        }

        if (user.IsServiceAccount || !hasher.Verify(command.Current, user.PasswordHash))
        {
            return AuthErrors.WrongCurrentPassword();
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
