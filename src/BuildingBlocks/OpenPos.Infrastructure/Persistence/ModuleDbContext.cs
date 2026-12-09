// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>
/// Base class of every module DbContext: one schema per module, snake_case naming, optimistic concurrency on
/// <c>Version</c>, audit columns, and enlistment in the shared <see cref="OpenPos.Application.Abstractions.Persistence.IDbSession"/> transaction.
/// </summary>
/// <remarks>
/// Derived contexts must expose a public constructor <c>(DbContextOptions&lt;TContext&gt; options, ModuleDbContextServices? services = null)</c>
/// and configure their model in <see cref="ConfigureModule"/>.
/// </remarks>
/// <param name="options">EF Core options built by <see cref="ModuleDbContextOptions"/>.</param>
/// <param name="services">Scoped collaborators; <see langword="null"/> at design time and in the migrator.</param>
public abstract class ModuleDbContext(DbContextOptions options, ModuleDbContextServices? services) : DbContext(options)
{

    /// <summary>The PostgreSQL schema that this module owns.</summary>
    protected abstract string Schema { get; }

    /// <summary>Configures the entities of the module. Runs after the default schema is set and before the concurrency conventions.</summary>
    /// <param name="modelBuilder">The model builder of the context.</param>
    protected abstract void ConfigureModule(ModelBuilder modelBuilder);

    /// <inheritdoc />
    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        ConfigureModule(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(IVersioned).IsAssignableFrom(entityType.ClrType) && entityType.FindProperty("Version") is not null)
            {
                modelBuilder.Entity(entityType.ClrType).Property("Version").IsConcurrencyToken();
            }
        }
    }

    /// <summary>Sets the version the client claims to have seen (<c>If-Match</c>); a stale value fails with a concurrency exception on save.</summary>
    /// <typeparam name="TEntity">The versioned entity type.</typeparam>
    /// <param name="entity">The tracked entity.</param>
    /// <param name="expectedVersion">The version that the client last saw.</param>
    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned =>
        Entry(entity).Property(nameof(IVersioned.Version)).OriginalValue = expectedVersion;

    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyConventions();
        EnlistInSessionTransaction();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc />
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyConventions();
        await EnlistInSessionTransactionAsync(cancellationToken);
        await OnSavingAsync(cancellationToken);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Runs inside the transaction of the session, right before the changes are written: where a module takes the row locks its writes depend on. Only the
    /// asynchronous save calls it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    protected virtual Task OnSavingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void EnlistInSessionTransaction()
    {
        if (services?.Session.Transaction is { } transaction && Database.CurrentTransaction?.GetDbTransaction() != transaction)
        {
            Database.UseTransaction(transaction);
        }
    }

    private async Task EnlistInSessionTransactionAsync(CancellationToken cancellationToken)
    {
        if (services?.Session.Transaction is { } transaction && Database.CurrentTransaction?.GetDbTransaction() != transaction)
        {
            await Database.UseTransactionAsync(transaction, cancellationToken);
        }
    }

    private void ApplyConventions()
    {
        var now = services?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
        var actorId = services?.Actor.UserId;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
            {
                continue;
            }

            if (entry.Entity is IAuditable auditable)
            {
                if (entry.State == EntityState.Added)
                {
                    auditable.StampCreated(now, actorId);
                }
                else
                {
                    auditable.StampUpdated(now);
                }
            }

            if (entry.Entity is IVersioned && entry.Metadata.FindProperty(nameof(IVersioned.Version)) is not null)
            {
                var version = entry.Property(nameof(IVersioned.Version));
                if (entry.State == EntityState.Added)
                {
                    version.CurrentValue = 1;
                }
                else
                {
                    version.CurrentValue = (int)version.OriginalValue! + 1;
                }
            }
        }
    }
}
