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

    /// <summary>
    /// The lock protocol of the kind of a payment method: every write that makes history of a method (a ledger line, a closing total, the cash method of a
    /// closing, a declared count) takes its row <c>FOR SHARE</c> here, a ledger line must carry the kind the method has now, and a declared count must be of a
    /// method that is not cash, as the declaration checked before the lock. Changing the kind takes the
    /// row <c>FOR UPDATE</c> before it looks for history, so either the change waits for the write and then sees it, or the write waits for the change and
    /// is refused (<see cref="PaymentMethodKindChangedException"/>).
    /// </summary>
    /// <inheritdoc />
    protected override async Task OnSavingAsync(CancellationToken cancellationToken)
    {
        var expected = new Dictionary<Guid, PaymentKind?>();
        var notCash = new HashSet<Guid>();
        void Use(Guid? id, PaymentKind? kind)
        {
            if (id is not { } methodId)
            {
                return;
            }

            if (expected.TryGetValue(methodId, out var known) && known is not null && kind is not null && known != kind)
            {
                throw new PaymentMethodKindChangedException();
            }

            expected[methodId] = kind ?? (expected.TryGetValue(methodId, out var previous) ? previous : null);
        }

        foreach (var entry in ChangeTracker.Entries())
        {
            switch (entry.Entity)
            {
                // A refund gives back a payment with the kind it was taken with: the method has history since that payment, so its kind can only differ
                // when it changed before kinds were fixed, and the refund must not be blocked by it. It still takes the lock.
                case CashSessionEntry line when entry.State == EntityState.Added:
                    Use(line.PaymentMethodId, line.Type == EntryType.SaleRefund ? null : line.KindSnapshot);
                    break;
                case CashSessionMethodTotal total when entry.State == EntityState.Added:
                    Use(total.PaymentMethodId, null);
                    break;
                case CashSession session when entry.State is EntityState.Added or EntityState.Modified:
                    if (entry.Property(nameof(CashSession.ClosingCashMethodId)).IsModified || entry.State == EntityState.Added)
                    {
                        Use(session.ClosingCashMethodId, PaymentKind.Cash);
                    }

                    if (entry.Property(nameof(CashSession.DeclaredMethodCounts)).IsModified || entry.State == EntityState.Added)
                    {
                        foreach (var count in session.DeclaredMethodCounts)
                        {
                            Use(count.MethodId, null);
                            notCash.Add(count.MethodId);
                        }
                    }

                    break;
            }
        }

        if (expected.Count == 0)
        {
            return;
        }

        var ids = expected.Keys.Order().ToArray();
        var current = await PaymentMethods
            .FromSqlInterpolated($"SELECT * FROM cash.payment_methods WHERE id = ANY({ids}) ORDER BY id FOR SHARE")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        foreach (var method in current)
        {
            if ((expected[method.Id] is { } kind && kind != method.Kind) || (notCash.Contains(method.Id) && method.Kind == PaymentKind.Cash))
            {
                throw new PaymentMethodKindChangedException();
            }
        }
    }

    /// <inheritdoc />
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CashDbContext).Assembly);
}

/// <summary>A write recorded a payment method with a kind it no longer has: the kind changed while the operation ran.</summary>
internal sealed class PaymentMethodKindChangedException() : InvalidOperationException("The kind of a payment method changed while the operation ran");
