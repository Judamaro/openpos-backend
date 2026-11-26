// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Application.Events;
using OpenPos.Modules.Identity.Application.Services;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.Modules.Identity.Domain;
using OpenPos.Modules.Identity.Domain.Security;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Application.Provisioning;

/// <summary>Public contract used by the setup wizard: creates the first administrator inside the caller's transaction.</summary>
internal sealed class IdentityProvisioningService(
    IUserRepository users,
    IIdentityUnitOfWork unitOfWork,
    PasswordPolicyService passwordPolicy,
    IPasswordHasher hasher,
    IAuditLog audit,
    IEventBus events) : IIdentityProvisioning
{
    public async Task<Result<ProvisionedUser>> CreateInitialAdminAsync(CreateInitialAdminRequest request, CancellationToken cancellationToken = default)
    {
        if (await users.AnyActiveAdminAsync(cancellationToken))
        {
            return Error.From(ErrorCodes.SetupAlreadyCompleted, detail: "An administrator already exists");
        }

        var username = User.NormalizeUsername(request.Username);
        if (username.IsFailure)
        {
            return Error.Validation("admin.username", "must be 3 to 64 characters: lowercase letters, digits, dot, dash or underscore", "invalid_username");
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
                return Error.Validation("admin.pin", "must be 4 to 6 digits and not trivial", "invalid_pin");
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
