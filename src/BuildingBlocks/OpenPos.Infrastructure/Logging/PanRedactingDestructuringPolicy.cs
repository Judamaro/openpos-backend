// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Logging;

/// <summary>Destructures dispatcher requests (<c>{@Command}</c>) as redacted JSON.</summary>
internal sealed class PanRedactingDestructuringPolicy : IDestructuringPolicy
{
    /// <inheritdoc />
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
