// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Services;

/// <summary>Applies the password policy of SEG-03 with the configured minimum length, the compromised list and the business names.</summary>
/// <param name="settings">The password and lockout policy.</param>
/// <param name="compromised">The list of compromised passwords.</param>
/// <param name="business">Reads the business names from the organization settings.</param>
internal sealed class PasswordPolicyService(
    ISecuritySettingsRepository settings,
    ICompromisedPasswordList compromised,
    IBusinessSettingsReader business)
{
    /// <summary>Judges a password against the policy.</summary>
    /// <param name="password">The candidate password.</param>
    /// <param name="username">The username that must not appear in the password, or null.</param>
    /// <param name="businessNames">The names to forbid; when null they are read from the business settings.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Success, or the first violated rule.</returns>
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
            : new[] { snapshot.LegalName, snapshot.TradeName ?? string.Empty }.Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
    }
}
