// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Public API used by the setup wizard (Organization). Joins the caller's transaction, so a failure rolls the whole setup back.</summary>
public interface IIdentityProvisioning
{
    /// <summary>
    /// Creates the first active user with the <c>admin</c> role on all branches. Applies the password and PIN policies.
    /// Fails with a password error code (PASSWORD_COMPROMISED, ...) or VALIDATION_FAILED; fails with SETUP_ALREADY_COMPLETED when an admin exists.
    /// </summary>
    /// <param name="request">The data of the administrator.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The created user, or the error that rejected the request.</returns>
    Task<Result<ProvisionedUser>> CreateInitialAdminAsync(CreateInitialAdminRequest request, CancellationToken cancellationToken = default);
}
