// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Maps the unique-index races (two simultaneous creations) to the same errors the handlers return for the sequential case.</summary>
internal sealed class UniqueViolationExceptionMapper : IExceptionMapper
{
    public Error? Map(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "ix_users_username" => Error.From(ErrorCodes.UsernameTaken),
            "ix_users_email" => Error.Validation("email", "is already in use", "email_taken"),
            "ix_roles_code" => Error.Validation("code", "is already in use", "role_code_taken"),
            _ => null,
        };
    }
}
