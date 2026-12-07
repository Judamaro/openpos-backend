// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>A user a terminal can authenticate offline with a PIN (OFF-01 RN-4).</summary>
/// <param name="Id">The user identifier.</param>
/// <param name="Username">The username.</param>
/// <param name="DisplayName">The full name.</param>
/// <param name="PinHash">The PIN hash exactly as stored (Argon2id, PHC-style string).</param>
/// <param name="Permissions">The permission codes the user holds in the branch.</param>
public sealed record OfflineUser(Guid Id, string Username, string DisplayName, string PinHash, IReadOnlyList<string> Permissions);

/// <summary>Public API of Identity for the offline bundle: who may sell or open a cash session in a branch, with the data to check a PIN without the server.</summary>
public interface IOfflineUserDirectory
{
    /// <summary>
    /// The active users with a PIN, without service accounts, whose roles apply to the branch (restricted to it or to every branch) and grant at least
    /// one of <paramref name="requiredPermissions"/>, ordered by username.
    /// </summary>
    /// <param name="branchId">The branch of the terminal.</param>
    /// <param name="requiredPermissions">The user needs at least one of them.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The eligible users.</returns>
    Task<IReadOnlyList<OfflineUser>> ListAsync(Guid branchId, IReadOnlyCollection<string> requiredPermissions, CancellationToken cancellationToken = default);
}
