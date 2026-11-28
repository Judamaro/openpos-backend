// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Services;

/// <summary>PIN rules that need data: not trivial (domain) and not equal to the PIN of another user of the same branch (hash comparison).</summary>
/// <param name="users">The user repository.</param>
/// <param name="hasher">Compares a PIN with the stored hashes.</param>
internal sealed class PinService(IUserRepository users, IPasswordHasher hasher)
{
    /// <summary>Validates a PIN for a user.</summary>
    /// <param name="pin">The candidate PIN.</param>
    /// <param name="user">The user the PIN is for; its role assignments define the branches in scope.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Success, or a validation error on <c>pin</c>.</returns>
    public async Task<Result> ValidateAsync(string? pin, User user, CancellationToken cancellationToken)
    {
        var policy = PinPolicy.Validate(pin);
        if (policy.IsFailure)
        {
            return policy;
        }

        var scope = user.Roles.Select(role => role.BranchId).Distinct().ToList();
        var others = await users.GetOtherPinHashesInScopeAsync(user.Id, scope, cancellationToken);
        return others.Any(hash => hasher.Verify(pin!, hash))
            ? UserErrors.PinNotAvailable()
            : Result.Success();
    }
}
