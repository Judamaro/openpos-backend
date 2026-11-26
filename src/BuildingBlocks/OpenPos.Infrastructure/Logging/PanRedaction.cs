// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Serilog.Core;
using Serilog.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Infrastructure.Json;
using OpenPos.SharedKernel.Security;

namespace OpenPos.Infrastructure.Logging;

/// <summary>Replaces card-number-shaped strings in every property of a log event (PAG-05 RN-3).</summary>
public sealed class PanRedactingEnricher : ILogEventEnricher
{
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

    internal static LogEventPropertyValue Redact(LogEventPropertyValue value)
    {
        switch (value)
        {
            case ScalarValue { Value: string text }:
                var masked = PanRedactor.Redact(text);
                return ReferenceEquals(masked, text) ? value : new ScalarValue(masked);
            case StructureValue structure:
                var props = structure.Properties.Select(p => new LogEventProperty(p.Name, Redact(p.Value))).ToList();
                return new StructureValue(props, structure.TypeTag);
            case SequenceValue sequence:
                return new SequenceValue(sequence.Elements.Select(Redact));
            case DictionaryValue dictionary:
                return new DictionaryValue(dictionary.Elements.Select(e => KeyValuePair.Create(e.Key, Redact(e.Value))));
            default:
                return value;
        }
    }
}

/// <summary>Destructures dispatcher requests (<c>{@Command}</c>) as redacted JSON.</summary>
public sealed class PanRedactingDestructuringPolicy : IDestructuringPolicy
{
    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, out LogEventPropertyValue result)
    {
        if (value is IBaseRequest)
        {
            var json = JsonSerializer.Serialize(value, value.GetType(), InternalJson.Options);
            result = new ScalarValue(PanRedactor.Redact(json));
            return true;
        }

        result = null!;
        return false;
    }
}

/// <summary>Last line of defence: redacts PANs in the rendered message (interpolated strings) before the inner sink sees it.</summary>
public sealed class PanRedactingSink(ILogEventSink inner) : ILogEventSink
{
    public void Emit(LogEvent logEvent)
    {
        var rendered = logEvent.RenderMessage();
        if (!SensitiveDataDetector.ContainsPan(rendered))
        {
            inner.Emit(logEvent);
            return;
        }

        var redacted = PanRedactor.Redact(rendered).Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);
        var template = new Serilog.Parsing.MessageTemplateParser().Parse(redacted);
        inner.Emit(new LogEvent(logEvent.Timestamp, logEvent.Level, logEvent.Exception, template, logEvent.Properties.Select(p => new LogEventProperty(p.Key, p.Value)), logEvent.TraceId ?? default, logEvent.SpanId ?? default));
    }
}
