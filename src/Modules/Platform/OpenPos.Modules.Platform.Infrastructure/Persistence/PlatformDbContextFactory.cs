// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OpenPos.Infrastructure.Persistence;

namespace OpenPos.Modules.Platform.Infrastructure.Persistence;

/// <summary>Design-time factory used by <c>dotnet ef migrations</c>; the connection string is never used to connect.</summary>
internal sealed class PlatformDbContextFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<PlatformDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=openpos;Username=openpos;Password=design-time-only";
        ModuleDbContextOptions.Configure(builder, PlatformDbContext.SchemaName, connectionString);
        return new PlatformDbContext(builder.Options);
    }
}
