// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpenPos.SharedKernel.Domain;

namespace OpenPos.Infrastructure.Persistence;

/// <summary>
/// Base class of every module DbContext: one schema per module, snake_case naming, optimistic concurrency on
/// <c>Version</c>, audit columns, and enlistment in the shared <see cref="OpenPos.Application.Abstractions.Persistence.IDbSession"/> transaction.
/// </summary>
/// <remarks>
/// Derived contexts must expose a public constructor <c>(DbContextOptions&lt;TContext&gt; options, ModuleDbContextServices? services = null)</c>
/// and configure their model in <see cref="ConfigureModule"/>.
/// </remarks>
public abstract class ModuleDbContext : DbContext
{
    private readonly ModuleDbContextServices? _services;

    protected ModuleDbContext(DbContextOptions options, ModuleDbContextServices? services)
        : base(options)
    {
        _services = services;
    }

    /// <summary>The PostgreSQL schema that this module owns.</summary>
    protected abstract string Schema { get; }

    protected abstract void ConfigureModule(ModelBuilder modelBuilder);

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
    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned =>
        Entry(entity).Property(nameof(IVersioned.Version)).OriginalValue = expectedVersion;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyConventions();
        EnlistInSessionTransaction();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyConventions();
        await EnlistInSessionTransactionAsync(cancellationToken);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnlistInSessionTransaction()
    {
        if (_services?.Session.Transaction is { } transaction && Database.CurrentTransaction?.GetDbTransaction() != transaction)
        {
            Database.UseTransaction(transaction);
        }
    }

    private async Task EnlistInSessionTransactionAsync(CancellationToken cancellationToken)
    {
        if (_services?.Session.Transaction is { } transaction && Database.CurrentTransaction?.GetDbTransaction() != transaction)
        {
            await Database.UseTransactionAsync(transaction, cancellationToken);
        }
    }

    private void ApplyConventions()
    {
        var now = _services?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
        var actorId = _services?.Actor.UserId;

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
