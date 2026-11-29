// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Optimistic-concurrency check shared by versioned entities that are not aggregate roots.</summary>
public static class VersionedExtensions
{
    /// <summary>Compares the version sent by the client (<c>If-Match</c>) with the loaded one.</summary>
    /// <param name="versioned">The loaded entity.</param>
    /// <param name="expectedVersion">Version the client believes the entity has.</param>
    /// <returns>Success when the versions match; a <see cref="ErrorCodes.VersionMismatch"/> failure otherwise.</returns>
    public static Result EnsureVersion(this IVersioned versioned, int expectedVersion) =>
        versioned.Version == expectedVersion
            ? Result.Success()
            : Result.Failure(Error.From(ErrorCodes.VersionMismatch, detail: $"expected {expectedVersion}, current {versioned.Version}"));
}
