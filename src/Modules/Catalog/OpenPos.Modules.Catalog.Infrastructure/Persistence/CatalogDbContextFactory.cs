// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OpenPos.Infrastructure.Persistence;

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence;

/// <summary>Design-time factory used by <c>dotnet ef migrations</c>; the connection string is never used to connect.</summary>
internal sealed class CatalogDbContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<CatalogDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=openpos;Username=openpos;Password=design-time-only";
        ModuleDbContextOptions.Configure(builder, CatalogDbContext.SchemaName, connectionString);
        return new CatalogDbContext(builder.Options);
    }
}
