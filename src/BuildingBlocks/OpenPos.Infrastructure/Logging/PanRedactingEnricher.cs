// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Logging;

/// <summary>Replaces card-number-shaped strings in every property of a log event (PAG-05 RN-3).</summary>
internal sealed class PanRedactingEnricher : ILogEventEnricher
{
    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var property in logEvent.Properties.ToList())
        {
            var redacted = Redact(property.Value);
            if (!ReferenceEquals(redacted, property.Value))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(property.Key, redacted));
            }
        }
    }

    /// <summary>Returns the value with every PAN-shaped string masked; the same instance when nothing changed.</summary>
    /// <param name="value">A Serilog property value.</param>
    /// <returns>The redacted value.</returns>
    internal static LogEventPropertyValue Redact(LogEventPropertyValue value)
    {
        switch (value)
        {
            case ScalarValue { Value: string text }:
                var masked = PanRedactor.Redact(text);
                return ReferenceEquals(masked, text) ? value : new ScalarValue(masked);
            case StructureValue structure:
                var properties = structure.Properties.Select(property => new LogEventProperty(property.Name, Redact(property.Value))).ToList();
                return new StructureValue(properties, structure.TypeTag);
            case SequenceValue sequence:
                return new SequenceValue(sequence.Elements.Select(Redact));
            case DictionaryValue dictionary:
                return new DictionaryValue(dictionary.Elements.Select(entry => KeyValuePair.Create(entry.Key, Redact(entry.Value))));
            default:
                return value;
        }
    }
}
