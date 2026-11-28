// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Write-side persistence of users.</summary>
public interface IUserRepository
{
    /// <summary>Starts tracking a new user.</summary>
    /// <param name="user">The user to add.</param>
    void Add(User user);

    /// <summary>The user with its role assignments, tracked.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The user, or null when it does not exist.</returns>
    Task<User?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Finds a user by its normalized username.</summary>
    /// <param name="username">The normalized username.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The user with its role assignments, or null.</returns>
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken);

    /// <summary>Checks whether a username is taken.</summary>
    /// <param name="username">The normalized username.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>True when a user has that username.</returns>
    Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken);

    /// <summary>Checks whether an email address is used by another user.</summary>
    /// <param name="email">The normalized email address.</param>
    /// <param name="exceptUserId">A user to ignore, or null.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>True when another user has that email.</returns>
    Task<bool> EmailExistsAsync(string email, Guid? exceptUserId, CancellationToken cancellationToken);

    /// <summary>Hashes of the PINs of the other active users that work in any of the branches (null entry = all branches).</summary>
    /// <param name="exceptUserId">The user whose PIN is being set.</param>
    /// <param name="branchIds">The branches the user works in.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The PIN hashes of the other users in scope.</returns>
    Task<IReadOnlyList<string>> GetOtherPinHashesInScopeAsync(Guid exceptUserId, IReadOnlyCollection<Guid?> branchIds, CancellationToken cancellationToken);

    /// <summary>True when an active user already holds the admin role (the setup wizard must not create a second first admin).</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>True when an active administrator exists.</returns>
    Task<bool> AnyActiveAdminAsync(CancellationToken cancellationToken);
}
