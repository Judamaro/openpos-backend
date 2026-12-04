// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Abstractions;

/// <summary>An entry of the <c>discount_reasons</c> catalog (POS-03 RN-5).</summary>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
/// <param name="IsActive">Whether it is active.</param>
public sealed record DiscountReasonInfo(string Code, string Name, bool IsActive);

/// <summary>
/// Persistence port of the sale aggregate. Everything runs in the transaction of the shared <c>IDbSession</c>. <see cref="LockAsync"/> serializes
/// the mutations of one sale (the second caller waits and then sees the new version, so a stale <c>If-Match</c> is a clean 412).
/// </summary>
public interface ISaleRepository
{
    /// <summary>The sale with its lines and their taxes (tracked), or null.</summary>
    Task<Sale?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary><c>SELECT ... FOR UPDATE</c> of the sale row; call it before <see cref="GetAsync"/> when the sale will be modified.</summary>
    Task<bool> LockAsync(Guid id, CancellationToken cancellationToken);

    /// <inheritdoc />
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    /// <inheritdoc />
    void Add(Sale sale);

    /// <inheritdoc />
    void Remove(Sale sale);

    /// <summary>Which of these payment ids exist already (the client chooses them, PAG-01).</summary>
    Task<IReadOnlySet<Guid>> FindExistingPaymentIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the parking lock of a register (a transaction-scoped advisory lock) so that counting and adding PARKED sales is serialized per
    /// register (POS-02 RN-3). Call it before <see cref="CountParkedAsync"/>.
    /// </summary>
    Task LockRegisterParkingAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>How many sales of the register are PARKED right now (committed rows, read after <see cref="LockRegisterParkingAsync"/>).</summary>
    Task<int> CountParkedAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>
    /// Ids of DRAFT or PARKED sales whose last activity is before <paramref name="cutoff"/>, locked with <c>FOR UPDATE SKIP LOCKED</c> (a sale being
    /// edited right now is skipped), at most <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> ClaimStaleDraftIdsAsync(DateTimeOffset cutoff, int limit, CancellationToken cancellationToken);
}

/// <summary>The i discount reason repository.</summary>
public interface IDiscountReasonRepository
{
    /// <inheritdoc />
    Task<DiscountReasonInfo?> FindAsync(string code, CancellationToken cancellationToken);

    /// <inheritdoc />
    Task<IReadOnlyList<DiscountReasonInfo>> ListAsync(bool activeOnly, CancellationToken cancellationToken);
}

/// <summary>The i sales unit of work.</summary>
public interface ISalesUnitOfWork
{
    /// <inheritdoc />
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Makes the optimistic check compare against the version the client saw (<c>If-Match</c>).</summary>
    void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned;

    /// <summary>Forgets every tracked change (a rejected operation must not leak into a later save of the same scope).</summary>
    void DiscardChanges();
}
