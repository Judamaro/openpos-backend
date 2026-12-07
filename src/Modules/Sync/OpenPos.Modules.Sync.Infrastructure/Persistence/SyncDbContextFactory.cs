// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence;

/// <summary>Design-time factory used by <c>dotnet ef migrations</c>; the connection string is never used to connect.</summary>
internal sealed class SyncDbContextFactory : IDesignTimeDbContextFactory<SyncDbContext>
{
    /// <inheritdoc />
    public SyncDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<SyncDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=openpos;Username=openpos;Password=design-time-only";
        ModuleDbContextOptions.Configure(builder, SyncDbContext.SchemaName, connectionString);
        return new SyncDbContext(builder.Options);
    }
}
