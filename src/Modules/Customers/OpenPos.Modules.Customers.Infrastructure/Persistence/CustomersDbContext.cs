// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Customers.Domain;

namespace OpenPos.Modules.Customers.Infrastructure.Persistence;

/// <summary>DbContext of the <c>customers</c> schema.</summary>
public sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    public const string SchemaName = "customers";

    public DbSet<Customer> Customers => Set<Customer>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CustomersDbContext).Assembly);
}
