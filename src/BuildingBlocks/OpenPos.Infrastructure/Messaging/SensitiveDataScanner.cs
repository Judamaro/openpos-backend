// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using OpenPos.SharedKernel.Security;

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Walks an object graph looking for string values shaped like a card number (PAG-05).</summary>
internal static class SensitiveDataScanner
{
    private const int MaxDepth = 8;
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropertyCache = new();

    /// <summary>Returns the path of the first offending string, or null. The value itself is never returned.</summary>
    public static string? FindPan(object? root) => Walk(root, string.Empty, 0);

    private static string? Walk(object? value, string path, int depth)
    {
        if (value is null || depth > MaxDepth)
        {
            return null;
        }

        if (value is string text)
        {
            return SensitiveDataDetector.ContainsPan(text) ? path : null;
        }

        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is decimal or DateTime or DateTimeOffset or Guid or TimeSpan or DateOnly or TimeOnly)
        {
            return null;
        }

        if (value is byte[])
        {
            return null; // binary uploads are not text
        }

        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                var found = Walk(entry.Value, $"{path}[{entry.Key}]", depth + 1);
                if (found is not null)
                {
                    return found;
                }
            }

            return null;
        }

        if (value is IEnumerable enumerable)
        {
            var index = 0;
            foreach (var item in enumerable)
            {
                var found = Walk(item, $"{path}[{index++}]", depth + 1);
                if (found is not null)
                {
                    return found;
                }
            }

            return null;
        }

        if (type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true)
        {
            return null;
        }

        foreach (var property in PropertyCache.GetOrAdd(type, static t => t
                     .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<SensitiveDataExemptAttribute>() is null)
                     .ToArray()))
        {
            var childPath = path.Length == 0 ? Json.NamingHelper.ToSnakeCase(property.Name) : $"{path}.{Json.NamingHelper.ToSnakeCase(property.Name)}";
            var found = Walk(property.GetValue(value), childPath, depth + 1);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}
