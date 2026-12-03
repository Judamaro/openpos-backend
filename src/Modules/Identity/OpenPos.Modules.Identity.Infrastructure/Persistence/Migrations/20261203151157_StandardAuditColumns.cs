// SPDX-License-Identifier: AGPL-3.0-or-later
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StandardAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "identity",
                table: "user_roles",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "identity",
                table: "user_roles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "identity",
                table: "user_roles",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "identity",
                table: "user_roles",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "identity",
                table: "role_permissions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "identity",
                table: "role_permissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "identity",
                table: "role_permissions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "identity",
                table: "role_permissions",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "identity",
                table: "permissions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "identity",
                table: "permissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "identity",
                table: "permissions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "identity",
                table: "permissions",
                type: "integer",
                nullable: false,
                defaultValueSql: "1");

            migrationBuilder.Sql(
                """
                UPDATE identity.user_roles link SET created_at = usr.created_at, updated_at = usr.created_at
                FROM identity.users usr WHERE usr.id = link.user_id;
                UPDATE identity.role_permissions link SET created_at = role.created_at, updated_at = role.created_at
                FROM identity.roles role WHERE role.id = link.role_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "identity",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "identity",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "identity",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "identity",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "identity",
                table: "role_permissions");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "identity",
                table: "role_permissions");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "identity",
                table: "role_permissions");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "identity",
                table: "role_permissions");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "identity",
                table: "permissions");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "identity",
                table: "permissions");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "identity",
                table: "permissions");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "identity",
                table: "permissions");
        }
    }
}
