// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Logging;

/// <summary>Last line of defence: redacts PANs in the rendered message (interpolated strings) before the inner sink sees it.</summary>
/// <param name="inner">The sink that receives the redacted events.</param>
internal sealed class PanRedactingSink(ILogEventSink inner) : ILogEventSink
{
    /// <inheritdoc />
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
        inner.Emit(new LogEvent(
            logEvent.Timestamp,
            logEvent.Level,
            logEvent.Exception,
            template,
            logEvent.Properties.Select(property => new LogEventProperty(property.Key, property.Value)),
            logEvent.TraceId ?? default,
            logEvent.SpanId ?? default));
    }
}
