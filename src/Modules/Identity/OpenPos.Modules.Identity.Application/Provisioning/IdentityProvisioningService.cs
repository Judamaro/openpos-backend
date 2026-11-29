// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Provisioning;

/// <summary>Public contract used by the setup wizard: creates the first administrator inside the caller's transaction.</summary>
/// <param name="users">The user repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="passwordPolicy">Applies the password policy.</param>
/// <param name="hasher">Hashes the password and PIN.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class IdentityProvisioningService(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    PasswordPolicyService passwordPolicy,
    IPasswordHasher hasher,
    IAuditLog audit,
    IEventBus events) : IIdentityProvisioning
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
}
