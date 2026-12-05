// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Status of a webhook subscription.</summary>
public enum WebhookStatus
{
    /// <summary>Receives deliveries.</summary>
    Active,

    /// <summary>Switched off by the administrator; pending deliveries were cancelled.</summary>
    Disabled,

    /// <summary>Switched off by the system after too many consecutive failures; pending deliveries wait.</summary>
    Suspended,
}
