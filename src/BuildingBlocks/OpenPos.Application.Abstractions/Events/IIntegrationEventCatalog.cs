// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Events;

/// <summary>One integration event type of the catalog.</summary>
/// <param name="Type">Wire name of the event (<c>sale.completed</c>).</param>
/// <param name="SchemaVersion">Version of the payload schema.</param>
public sealed record IntegrationEventDescriptor(string Type, int SchemaVersion);

/// <summary>
/// Every integration event type the installation can publish: all the <see cref="IntegrationEventTypeAttribute"/> types declared in the
/// <c>Contracts</c> assemblies of the loaded modules, whether or not any handler consumes them.
/// </summary>
public interface IIntegrationEventCatalog
{
    /// <summary>Gets the event types ordered by name.</summary>
    IReadOnlyList<IntegrationEventDescriptor> Types { get; }

    /// <summary>Finds an event type by its wire name.</summary>
    /// <param name="type">Wire name.</param>
    /// <returns>The descriptor, or null when the type is unknown.</returns>
    IntegrationEventDescriptor? Find(string type);
}
