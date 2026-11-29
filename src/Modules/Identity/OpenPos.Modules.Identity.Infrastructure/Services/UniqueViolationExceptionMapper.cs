// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Maps the unique-index races (two simultaneous creations) to the same errors the handlers return for the sequential case.</summary>
internal sealed class UniqueViolationExceptionMapper : IExceptionMapper
{
    /// <inheritdoc />
    public Error? Map(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "ix_users_username" => UserErrors.UsernameTaken(),
            "ix_users_email" => UserErrors.EmailTaken(),
            "ix_roles_code" => RoleErrors.CodeTaken(),
            _ => null,
        };
    }
}
