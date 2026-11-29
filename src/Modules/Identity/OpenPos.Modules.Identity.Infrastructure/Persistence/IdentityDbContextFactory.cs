// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence;

/// <summary>Design-time factory used by <c>dotnet ef migrations</c>; the connection string is never used to connect.</summary>
internal sealed class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    /// <inheritdoc />
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<IdentityDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=openpos;Username=openpos;Password=design-time-only";
        ModuleDbContextOptions.Configure(builder, IdentityDbContext.SchemaName, connectionString);
        return new IdentityDbContext(builder.Options);
    }
}
