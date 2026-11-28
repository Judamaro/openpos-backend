// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Events;

/// <summary>
/// Marker of an integration event payload (published through the transactional outbox). Payloads live in the
/// <c>Contracts</c> project of the publishing module so other modules can subscribe to them.
/// </summary>
public interface IIntegrationEvent;

/// <summary>Declares the wire name (<c>sale.completed</c>) and schema version of an integration event payload.</summary>
/// <param name="type">Wire name of the event.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class IntegrationEventTypeAttribute(string type) : Attribute
{
    /// <summary>Gets the wire name of the event, for example <c>sale.completed</c>.</summary>
    public string Type { get; } = type;

    /// <summary>Gets or initializes the schema version of the payload.</summary>
    public int SchemaVersion { get; init; } = 1;
}

/// <summary>A changed field with its previous and new value (event payloads and audit diffs).</summary>
/// <param name="Field">Name of the changed field.</param>
/// <param name="Old">Value before the change.</param>
/// <param name="New">Value after the change.</param>
public sealed record FieldChange(string Field, object? Old, object? New);
