// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Cash.Domain;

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
    public const string SchemaName = "cash";

    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();

    public DbSet<CashSession> CashSessions => Set<CashSession>();

    public DbSet<CashSessionMethodTotal> MethodTotals => Set<CashSessionMethodTotal>();

    public DbSet<CashSessionEntry> Entries => Set<CashSessionEntry>();

    public DbSet<CashMovement> Movements => Set<CashMovement>();

    public DbSet<CashMovementReason> MovementReasons => Set<CashMovementReason>();

    public DbSet<RegisterCashSettings> RegisterSettings => Set<RegisterCashSettings>();

    internal DbSet<CashSessionCounterRow> SessionCounters => Set<CashSessionCounterRow>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CashDbContext).Assembly);
}
