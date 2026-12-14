// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillClosingCashMethod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ClosingCashMethodBackfill.Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Forward-only data fix: the backfilled values are valid, so there is nothing to undo.
        }
    }
}
