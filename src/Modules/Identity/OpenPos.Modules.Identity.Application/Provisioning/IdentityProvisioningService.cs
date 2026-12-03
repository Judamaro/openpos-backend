// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Provisioning;

/// <summary>Public contract used by the setup wizard: creates the first administrator inside the caller's transaction.</summary>
/// <param name="users">The user repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="passwordPolicy">Applies the password policy.</param>
/// <param name="hasher">Hashes the password and PIN.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="clock">The clock.</param>
internal sealed class IdentityProvisioningService(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    PasswordPolicyService passwordPolicy,
    IPasswordHasher hasher,
    IAuditLog audit,
    IEventBus events,
    IClock clock) : IIdentityProvisioning
{
    /// <inheritdoc />
    public async Task<Result<ProvisionedUser>> CreateInitialAdminAsync(CreateInitialAdminRequest request, CancellationToken cancellationToken = default)
    {
        if (await users.AnyActiveAdminAsync(cancellationToken))
        {
            return UserErrors.AdministratorAlreadyExists();
        }

        var username = User.NormalizeUsername(request.Username);
        if (username.IsFailure)
        {
            return UserErrors.InvalidAdminUsername();
        }

        var policy = await passwordPolicy.ValidateAsync(request.Password, username.Value, request.BusinessNames, cancellationToken);
        if (policy.IsFailure)
        {
            return policy.Error;
        }

        if (!string.IsNullOrEmpty(request.Pin))
        {
            var pin = PinPolicy.Validate(request.Pin);
            if (pin.IsFailure)
            {
                return UserErrors.InvalidAdminPin();
            }
        }

        var user = User.Create(username.Value, request.FullName, request.Email, hasher.Hash(request.Password), isServiceAccount: false, mustChangePassword: false);
        if (user.IsFailure)
        {
            return user.Error;
        }

        user.Value.ReplaceRoles([new RoleAssignment(SystemRoles.AdminId, null)]);
        if (!string.IsNullOrEmpty(request.Pin))
        {
            user.Value.SetPin(hasher.Hash(request.Pin));
        }

        users.Add(user.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("users.user.created", "user", user.Value.Id.ToString(), After: new { user.Value.Username, user.Value.FullName, role = SystemRoles.AdminCode, initial_admin = true }, ActorId: user.Value.Id),
            cancellationToken);
        await events.PublishAsync(new UserCreated(user.Value.Id, user.Value.Username, user.Value.FullName, false), cancellationToken: cancellationToken);
        return new ProvisionedUser(user.Value.Id, user.Value.Username);
    }

    /// <inheritdoc />
    public async Task<Result> ValidateAdministratorAsync(UpsertAdministratorRequest request, CancellationToken cancellationToken = default)
    {
        var username = User.NormalizeUsername(request.Username);
        if (username.IsFailure)
        {
            return UserErrors.InvalidAdminUsername();
        }

        if (await users.GetByUsernameAsync(username.Value, cancellationToken) is { IsServiceAccount: true })
        {
            return UserErrors.InvalidAdminUsername();
        }

        return await passwordPolicy.ValidateAsync(request.Password, username.Value, null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<ProvisionedUser>> UpsertAdministratorAsync(UpsertAdministratorRequest request, CancellationToken cancellationToken = default)
    {
        var validation = await ValidateAdministratorAsync(request, cancellationToken);
        if (validation.IsFailure)
        {
            return validation.Error;
        }

        var username = User.NormalizeUsername(request.Username).Value;
        var now = clock.UtcNow;
        var user = await users.GetByUsernameAsync(username, cancellationToken);
        var created = user is null;
        if (user is null)
        {
            var newUser = User.Create(username, username, null, hasher.Hash(request.Password), isServiceAccount: false, mustChangePassword: false);
            if (newUser.IsFailure)
            {
                return newUser.Error;
            }

            user = newUser.Value;
            users.Add(user);
        }
        else
        {
            user.SetPassword(hasher.Hash(request.Password), mustChange: false, now);
            user.Enable();
        }

        user.Assign(SystemRoles.AdminId, null);
        user.BumpPermVersion();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(created ? "users.user.created" : "users.user.updated", "user", user.Id.ToString(), After: new { user.Username, role = SystemRoles.AdminCode, import_admin = true }, ActorId: user.Id),
            cancellationToken);
        if (created)
        {
            await events.PublishAsync(new UserCreated(user.Id, user.Username, user.FullName, false), cancellationToken: cancellationToken);
        }
        else
        {
            await events.PublishAsync(new UserUpdated(user.Id, user.Username, ["password", "roles", "status"]), cancellationToken: cancellationToken);
        }

        return new ProvisionedUser(user.Id, user.Username);
    }
}
