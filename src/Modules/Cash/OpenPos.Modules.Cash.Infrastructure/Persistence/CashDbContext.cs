// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence;

/// <summary>Per-register counter behind the session numbers.</summary>
internal sealed class CashSessionCounterRow
{
    public Guid RegisterId { get; set; }

    public long LastNumber { get; set; }
}

/// <summary>DbContext of the <c>cash</c> schema: payment methods, sessions, the append-only ledger and movements.</summary>
public sealed class CashDbContext(DbContextOptions<CashDbContext> options, ModuleDbContextServices? services = null)
    : ModuleDbContext(options, services)
{
    /// <summary>The PostgreSQL schema of the module.</summary>
    public const string SchemaName = "cash";

    /// <summary>Gets the payment methods.</summary>
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();

    /// <summary>Gets the cash sessions.</summary>
    public DbSet<CashSession> CashSessions => Set<CashSession>();

    /// <summary>Gets the method totals.</summary>
    public DbSet<CashSessionMethodTotal> MethodTotals => Set<CashSessionMethodTotal>();

    /// <summary>Gets the entries.</summary>
    public DbSet<CashSessionEntry> Entries => Set<CashSessionEntry>();

    /// <summary>Gets the movements.</summary>
    public DbSet<CashMovement> Movements => Set<CashMovement>();

    /// <summary>Gets the movement reasons.</summary>
    public DbSet<CashMovementReason> MovementReasons => Set<CashMovementReason>();

    /// <summary>Gets the register settings.</summary>
    public DbSet<RegisterCashSettings> RegisterSettings => Set<RegisterCashSettings>();

    internal DbSet<CashSessionCounterRow> SessionCounters => Set<CashSessionCounterRow>();

    /// <inheritdoc />
    protected override string Schema => SchemaName;

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CashDbContext).Assembly);
}
