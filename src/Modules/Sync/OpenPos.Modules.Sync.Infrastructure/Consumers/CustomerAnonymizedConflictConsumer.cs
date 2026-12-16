// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Consumers;

/// <summary>
/// Redacts the personal data copied in the <c>CUSTOMER_DUPLICATE</c> conflicts of a customer that was anonymized (ADR 0017 section 13) and anonymizes the archived
/// customers that were merged into it: they are the same person and keep the name that the merge did not clear. The outbox delivers it at least once and the inbox
/// row makes it effectively once; a redelivery finds nothing left to redact and nothing archived to anonymize.
/// </summary>
/// <param name="redactor">The redactor.</param>
/// <param name="merge">The Customers contract that anonymizes an archived customer.</param>
/// <param name="clock">The clock.</param>
internal sealed class CustomerAnonymizedConflictConsumer(ConflictPiiRedactor redactor, ICustomerMerge merge, IClock clock) : IIntegrationEventHandler<CustomerAnonymized>
{
    /// <inheritdoc />
    public async Task HandleAsync(IntegrationEventEnvelope<CustomerAnonymized> envelope, CancellationToken cancellationToken)
    {
        var customerId = envelope.Payload.CustomerId;
        await redactor.RedactForCustomerAsync(customerId, clock.UtcNow, cancellationToken);
        foreach (var mergedId in await redactor.MergedIntoAsync(customerId, cancellationToken))
        {
            var anonymized = await merge.AnonymizeArchivedAsync(mergedId, cancellationToken);
            if (anonymized.IsFailure)
            {
                // Retryable (the contact changed under the locks): the outbox delivers the event again.
                throw new InvalidOperationException($"The customer merged into {customerId} could not be anonymized: {anonymized.Error.Code}");
            }
        }
    }
}
