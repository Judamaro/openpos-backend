// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OpenPos.Infrastructure.Persistence;

namespace OpenPos.Modules.Organization.Infrastructure.Persistence;

/// <summary>Design-time factory used by <c>dotnet ef migrations</c>; the connection string is never used to connect.</summary>
internal sealed class OrganizationDbContextFactory : IDesignTimeDbContextFactory<OrganizationDbContext>
{
    public OrganizationDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<OrganizationDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=openpos;Username=openpos;Password=design-time-only";
        ModuleDbContextOptions.Configure(builder, OrganizationDbContext.SchemaName, connectionString);
        return new OrganizationDbContext(builder.Options);
    }
}
