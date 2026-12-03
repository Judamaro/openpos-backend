// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Maps the unique-index races of branches and registers (two simultaneous creations or prefix changes) to the errors the handlers return sequentially.</summary>
internal sealed class OrganizationUniqueViolationMapper : IExceptionMapper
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
            "ix_branches_code" => BranchErrors.CodeTaken(),
            "ix_branches_is_main" => BranchErrors.MainConflict(),
            "ix_registers_branch_id_code" => RegisterErrors.CodeTaken(),
            "ix_registers_ticket_prefix" or "ix_retired_ticket_prefixes_prefix" => RegisterErrors.TicketPrefixTaken(),
            _ => null,
        };
    }
}
