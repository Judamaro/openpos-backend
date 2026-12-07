// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence;

/// <summary>DbContext of the <c>organization</c> schema: business settings, currencies, branches, registers and terminals.</summary>
/// <param name="options">EF Core options.</param>
/// <param name="services">Shared services of the module contexts (audit stamps, versioning).</param>
internal sealed class OrganizationDbContext(DbContextOptions<OrganizationDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>Name of the PostgreSQL schema that holds the module tables.</summary>
    public const string SchemaName = "organization";

    /// <summary>Gets the single business settings row.</summary>
    public DbSet<BusinessSettings> BusinessSettings => Set<BusinessSettings>();

    /// <summary>Gets the ISO 4217 currencies.</summary>
    public DbSet<CurrencyEntry> Currencies => Set<CurrencyEntry>();

    /// <summary>Gets the bills and coins of each currency.</summary>
    public DbSet<CurrencyDenomination> CurrencyDenominations => Set<CurrencyDenomination>();

    /// <summary>Gets the branches.</summary>
    public DbSet<Branch> Branches => Set<Branch>();

    /// <summary>Gets the cash registers.</summary>
    public DbSet<Register> Registers => Set<Register>();

    /// <summary>Gets the ticket prefixes that registers stopped using.</summary>
    public DbSet<RetiredTicketPrefix> RetiredTicketPrefixes => Set<RetiredTicketPrefix>();

    /// <summary>Gets the paired terminals.</summary>
    public DbSet<Terminal> Terminals => Set<Terminal>();

    /// <summary>Gets the ticket number blocks reserved for terminals (OFF-01).</summary>
    public DbSet<TicketNumberBlock> TicketNumberBlocks => Set<TicketNumberBlock>();

    /// <summary>Gets the terminal pairing codes.</summary>
    public DbSet<TerminalPairingCode> TerminalPairingCodes => Set<TerminalPairingCode>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrganizationDbContext).Assembly);
}
