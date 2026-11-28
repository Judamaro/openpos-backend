// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>The state of a payment (PAG-01 model).</summary>
public enum PaymentStatus
{
    /// <summary>Captured: the money was received. The only state a payment is created in during the MVP.</summary>
    Captured,

    /// <summary>Waiting for a provider confirmation (Fase 2 plugins); blocks the closing of the cash session.</summary>
    Pending,

    /// <summary>The provider rejected it.</summary>
    Failed,

    /// <summary>Returned to the customer because the sale was voided.</summary>
    Refunded,
}
