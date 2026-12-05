// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>Whether an event type or pattern can be subscribed to: it is in the catalog, <c>*</c>, the synthetic ping or a prefix wildcard that matches some type.</summary>
internal static class EventTypeCatalogRules
{
    /// <summary>Checks a type or pattern.</summary>
    /// <param name="catalog">The event catalog.</param>
    /// <param name="type">The type or pattern.</param>
    /// <returns>True when a subscription may name it.</returns>
    public static bool IsKnown(IIntegrationEventCatalog catalog, string type)
    {
        if (type == EventTypePattern.All || type == WebhookLimits.PingType)
        {
            return true;
        }

        return EventTypePattern.IsWildcard(type)
            ? catalog.Types.Any(descriptor => EventTypePattern.Matches(type, descriptor.Type))
            : catalog.Find(type) is not null;
    }
}
