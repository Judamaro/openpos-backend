// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Status of a webhook delivery.</summary>
public enum DeliveryStatus
{
    /// <summary>Waiting for its first attempt.</summary>
    Pending,

    /// <summary>An attempt failed and the next one is scheduled.</summary>
    Retrying,

    /// <summary>The endpoint answered 2xx.</summary>
    Succeeded,

    /// <summary>Every attempt failed: the dead letter queue, only resent by hand.</summary>
    Dead,

    /// <summary>Dropped because the subscription was disabled or deleted.</summary>
    Cancelled,
}
