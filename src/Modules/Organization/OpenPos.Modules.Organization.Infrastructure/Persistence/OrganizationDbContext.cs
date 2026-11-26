// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Organization.Domain;

namespace OpenPos.Modules.Organization.Infrastructure.Persistence;

/// <summary>DbContext of the <c>organization</c> schema: business settings, currencies, branches, registers and terminals.</summary>
public sealed class OrganizationDbContext(DbContextOptions<OrganizationDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    public const string SchemaName = "organization";

    public DbSet<BusinessSettings> BusinessSettings => Set<BusinessSettings>();

    public DbSet<CurrencyEntry> Currencies => Set<CurrencyEntry>();

    public DbSet<CurrencyDenomination> CurrencyDenominations => Set<CurrencyDenomination>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<Register> Registers => Set<Register>();

    public DbSet<Terminal> Terminals => Set<Terminal>();

    public DbSet<TerminalPairingCode> TerminalPairingCodes => Set<TerminalPairingCode>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrganizationDbContext).Assembly);
}
