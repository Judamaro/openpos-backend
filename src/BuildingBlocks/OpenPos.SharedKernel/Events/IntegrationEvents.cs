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

/// <summary>
/// A changed field with its previous and new value (event payloads and audit diffs). Decimal values are stored as invariant decimal strings
/// (<c>"0.19"</c>, never a JSON number), so no event or audit payload carries a floating point looking number (spec 0.1 / D-07).
/// </summary>
public sealed record FieldChange
{
    /// <summary>Initializes a new instance of the <see cref="FieldChange"/> record.</summary>
    /// <param name="field">Name of the changed field.</param>
    /// <param name="old">Value before the change.</param>
    /// <param name="new">Value after the change.</param>
    public FieldChange(string field, object? old, object? @new)
    {
        Field = field;
        Old = Normalize(old);
        New = Normalize(@new);
    }

    /// <summary>Gets the name of the changed field.</summary>
    public string Field { get; init; }

    /// <summary>Gets the value before the change.</summary>
    public object? Old { get; init; }

    /// <summary>Gets the value after the change.</summary>
    public object? New { get; init; }

    private static object? Normalize(object? value) =>
        value is decimal number ? number.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) : value;
}
