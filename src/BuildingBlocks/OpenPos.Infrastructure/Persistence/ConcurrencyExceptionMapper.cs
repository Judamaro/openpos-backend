// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>EF Core optimistic-concurrency failures become <c>VERSION_MISMATCH</c> (412).</summary>
internal sealed class ConcurrencyExceptionMapper : IExceptionMapper
{
    /// <inheritdoc />
    public Error? Map(Exception exception) =>
        exception is DbUpdateConcurrencyException
            ? Error.From(ErrorCodes.VersionMismatch, detail: "The resource was modified by someone else")
            : null;
}
