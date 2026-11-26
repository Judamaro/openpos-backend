// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Events;

/// <summary>
/// Marker of an integration event payload (published through the transactional outbox). Payloads live in the
/// <c>Contracts</c> project of the publishing module so other modules can subscribe to them.
/// </summary>
public interface IIntegrationEvent;

/// <summary>Declares the wire name (<c>sale.completed</c>) and schema version of an integration event payload.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class IntegrationEventTypeAttribute(string type) : Attribute
{
    public string Type { get; } = type;

    public int SchemaVersion { get; init; } = 1;
}

/// <summary>A changed field with its previous and new value (event payloads and audit diffs).</summary>
public sealed record FieldChange(string Field, object? Old, object? New);
