// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence;

/// <summary>Persistence of the webhook subscriptions over the module DbContext and the shared request transaction.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session (row locks).</param>
internal sealed class WebhookRepository(IntegrationsDbContext db, IDbSession session) : IWebhookRepository
{
    /// <inheritdoc />
    public void Add(WebhookSubscription subscription) => db.WebhookSubscriptions.Add(subscription);

    /// <inheritdoc />
    public Task<WebhookSubscription?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.WebhookSubscriptions.SingleOrDefaultAsync(subscription => subscription.Id == id && subscription.DeletedAt == null, cancellationToken);

    /// <inheritdoc />
    public async Task<WebhookSubscription?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>(
            "SELECT id FROM integrations.webhook_subscriptions WHERE id = @id AND deleted_at IS NULL FOR UPDATE",
            new { id },
            cancellationToken);
        return locked.Any() ? await db.WebhookSubscriptions.SingleAsync(subscription => subscription.Id == id, cancellationToken) : null;
    }

    /// <inheritdoc />
    public Task<int> CountAsync(CancellationToken cancellationToken) =>
        db.WebhookSubscriptions.CountAsync(subscription => subscription.DeletedAt == null, cancellationToken);

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
