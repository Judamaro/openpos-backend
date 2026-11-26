// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Persistence;

/// <summary>EF Core optimistic-concurrency failures become <c>VERSION_MISMATCH</c> (412).</summary>
internal sealed class ConcurrencyExceptionMapper : IExceptionMapper
{
    public Error? Map(Exception exception) =>
        exception is DbUpdateConcurrencyException
            ? Error.From(ErrorCodes.VersionMismatch, detail: "The resource was modified by someone else")
            : null;
}
