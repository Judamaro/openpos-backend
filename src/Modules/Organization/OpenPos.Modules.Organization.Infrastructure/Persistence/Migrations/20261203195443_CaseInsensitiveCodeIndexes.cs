// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// CFG-04: branch codes, register codes (per branch) and ticket prefixes are unique ignoring case. EF Core cannot model expression
    /// indexes, so the model keeps its plain unique indexes (same names) and this migration replaces them by <c>lower(...)</c> ones.
    /// Existing rows stay valid: the setup wizard stored upper-case codes and one prefix ("A-"), so no pair collides.
    /// </summary>
    public partial class CaseInsensitiveCodeIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS organization.ix_branches_code;");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_branches_code ON organization.branches (lower(code));");
            migrationBuilder.Sql("DROP INDEX IF EXISTS organization.ix_registers_branch_id_code;");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_registers_branch_id_code ON organization.registers (branch_id, lower(code));");
            migrationBuilder.Sql("DROP INDEX IF EXISTS organization.ix_registers_ticket_prefix;");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_registers_ticket_prefix ON organization.registers (lower(ticket_prefix));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS organization.ix_branches_code;");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_branches_code ON organization.branches (code);");
            migrationBuilder.Sql("DROP INDEX IF EXISTS organization.ix_registers_branch_id_code;");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_registers_branch_id_code ON organization.registers (branch_id, code);");
            migrationBuilder.Sql("DROP INDEX IF EXISTS organization.ix_registers_ticket_prefix;");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ix_registers_ticket_prefix ON organization.registers (ticket_prefix);");
        }
    }
}
