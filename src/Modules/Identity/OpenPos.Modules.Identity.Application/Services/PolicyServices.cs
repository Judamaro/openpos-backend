// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Domain;
using OpenPos.Modules.Identity.Domain.Security;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Application.Services;

/// <summary>Applies the password policy of SEG-03 with the configured minimum length, the compromised list and the business names.</summary>
internal sealed class PasswordPolicyService(
    ISecuritySettingsRepository settings,
    ICompromisedPasswordList compromised,
    IBusinessSettingsReader business)
{
    /// <param name="businessNames">The names to forbid; when null they are read from the business settings.</param>
    public async Task<Result> ValidateAsync(string password, string? username, IReadOnlyCollection<string>? businessNames, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var names = businessNames ?? await ReadBusinessNamesAsync(cancellationToken);
        return PasswordPolicy.Validate(new PasswordPolicyInput(password, username, names, current.MinLength, compromised.Contains));
    }

    private async Task<IReadOnlyCollection<string>> ReadBusinessNamesAsync(CancellationToken cancellationToken)
    {
        var snapshot = await business.GetAsync(cancellationToken);
        return snapshot is null
            ? []
            : new[] { snapshot.LegalName, snapshot.TradeName ?? string.Empty }.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
    }
}

/// <summary>PIN rules that need data: not trivial (domain) and not equal to the PIN of another user of the same branch (hash comparison).</summary>
internal sealed class PinService(IUserRepository users, IPasswordHasher hasher)
{
    public async Task<Result> ValidateAsync(string? pin, User user, CancellationToken cancellationToken)
    {
        var policy = PinPolicy.Validate(pin);
        if (policy.IsFailure)
        {
            return policy;
        }

        var scope = user.Roles.Select(r => r.BranchId).Distinct().ToList();
        var others = await users.GetOtherPinHashesInScopeAsync(user.Id, scope, cancellationToken);
        return others.Any(hash => hasher.Verify(pin!, hash))
            ? Error.Validation("pin", "is not available, choose another one", "pin_not_allowed")
            : Result.Success();
    }
}
