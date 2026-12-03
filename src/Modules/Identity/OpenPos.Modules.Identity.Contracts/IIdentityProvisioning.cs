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

    /// <summary>Checks the username and the password policy for <see cref="UpsertAdministratorAsync" /> without changing anything.</summary>
    /// <param name="request">The administrator.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Success, or the error that would reject the request.</returns>
    Task<Result> ValidateAdministratorAsync(UpsertAdministratorRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the user (or, when the username exists, takes it over) as an active administrator on all branches with a usable password and no pending
    /// password change. Used by <c>pos import-full</c> after the data of another installation was loaded. Joins the caller's transaction.
    /// </summary>
    /// <param name="request">The administrator.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The user, or the error that rejected the request.</returns>
    Task<Result<ProvisionedUser>> UpsertAdministratorAsync(UpsertAdministratorRequest request, CancellationToken cancellationToken = default);
}
