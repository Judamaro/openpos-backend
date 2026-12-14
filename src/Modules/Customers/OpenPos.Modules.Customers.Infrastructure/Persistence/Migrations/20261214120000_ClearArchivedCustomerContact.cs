// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClearArchivedCustomerContact : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A customer merged into another (OFF-03) keeps only its name: the document, phone and e-mail that the survivor holds no longer stay on the archived record
            // (Customer.Archive does the same from now on). search_text is rebuilt as the domain does for a name-only customer: the name trimmed, lower case, without diacritics.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS unaccent;");
            migrationBuilder.Sql(
                """
                UPDATE customers.customers
                SET document_type = NULL,
                    document_number = NULL,
                    phone_e164 = NULL,
                    email = NULL,
                    search_text = lower(public.unaccent(btrim(full_name)))
                WHERE status = 'ARCHIVED';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Forward-only: the cleared contact data is not recoverable.
        }
    }
}
