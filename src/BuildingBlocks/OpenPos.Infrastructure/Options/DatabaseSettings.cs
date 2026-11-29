// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Options;

/// <summary>
/// Resolved database settings shared by the data source, the migration runner and the CLI. <see cref="MigrationsConnectionString"/>
/// (<c>ConnectionStrings:Migrations</c>) is optional: it lets deployments run DDL with an owner role while the application
/// itself connects as the restricted <c>openpos_app</c> role. <see cref="AppRolePassword"/> (<c>Database:AppRolePassword</c>), when set, is
/// applied by the migrator to that role (it becomes a LOGIN role) after the migrations ran.
/// </summary>
/// <param name="ConnectionString">Connection string of the application (<c>ConnectionStrings:Default</c>).</param>
/// <param name="MigrationsConnectionString">Optional connection string with DDL rights (<c>ConnectionStrings:Migrations</c>).</param>
/// <param name="AppRolePassword">Optional password the migrator gives to the <c>openpos_app</c> role (<c>Database:AppRolePassword</c>).</param>
public sealed record DatabaseSettings(string ConnectionString, string? MigrationsConnectionString = null, string? AppRolePassword = null)
{
    /// <summary>Gets the connection string used to apply migrations: the migrations one when set, the application one otherwise.</summary>
    public string MigrationString =>
        string.IsNullOrWhiteSpace(MigrationsConnectionString) ? ConnectionString : MigrationsConnectionString;
}
