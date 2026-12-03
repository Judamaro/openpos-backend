// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence;

/// <summary>Design-time factory used by <c>dotnet ef migrations</c>; the connection string is never used to connect.</summary>
internal sealed class PurchasingDbContextFactory : IDesignTimeDbContextFactory<PurchasingDbContext>
{
    /// <inheritdoc />
    public PurchasingDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<PurchasingDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Database=openpos;Username=openpos;Password=design-time-only";
        ModuleDbContextOptions.Configure(builder, PurchasingDbContext.SchemaName, connectionString);
        return new PurchasingDbContext(builder.Options);
    }
}
