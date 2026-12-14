// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Consumers;

/// <summary>
/// Redacts the personal data copied in the <c>CUSTOMER_DUPLICATE</c> conflicts of a customer that was anonymized (ADR 0017 section 13). The outbox delivers
/// it at least once and the inbox row makes it effectively once; a redelivery would also find nothing left to redact.
/// </summary>
/// <param name="redactor">The redactor.</param>
/// <param name="clock">The clock.</param>
internal sealed class CustomerAnonymizedConflictConsumer(ConflictPiiRedactor redactor, IClock clock) : IIntegrationEventHandler<CustomerAnonymized>
{
    /// <inheritdoc />
    public async Task HandleAsync(IntegrationEventEnvelope<CustomerAnonymized> envelope, CancellationToken cancellationToken) =>
        await redactor.RedactForCustomerAsync(envelope.Payload.CustomerId, clock.UtcNow, cancellationToken);
}
