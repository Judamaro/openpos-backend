// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Data of the first administrator created by the setup wizard.</summary>
/// <param name="BusinessNames">Legal and trade name of the business: a password containing any of them is rejected (SEG-03).</param>
public sealed record CreateInitialAdminRequest(
    string Username,
    string FullName,
    string? Email,
    string Password,
    string? Pin,
    IReadOnlyList<string> BusinessNames);

public sealed record ProvisionedUser(Guid UserId, string Username);

/// <summary>Public API used by the setup wizard (Organization). Joins the caller's transaction, so a failure rolls the whole setup back.</summary>
public interface IIdentityProvisioning
{
    /// <summary>
    /// Creates the first active user with the <c>admin</c> role on all branches. Applies the password and PIN policies.
    /// Fails with a password error code (PASSWORD_COMPROMISED, ...) or VALIDATION_FAILED; fails with SETUP_ALREADY_COMPLETED when an admin exists.
    /// </summary>
    Task<Result<ProvisionedUser>> CreateInitialAdminAsync(CreateInitialAdminRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Public API used by Organization when a terminal is revoked (CFG-04).</summary>
public interface ISessionRevocation
{
    /// <summary>Revokes every auth session (refresh token family) bound to the terminal. Returns how many sessions were revoked.</summary>
    Task<int> RevokeTerminalSessionsAsync(Guid terminalId, CancellationToken cancellationToken = default);
}

public sealed record UserSummary(Guid Id, string Username, string FullName, bool IsActive);

/// <summary>Read-only user lookup for other modules (cashier names in reports, cash sessions, receipts).</summary>
public interface IUserDirectory
{
    Task<UserSummary?> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, UserSummary>> GetManyAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default);
}
