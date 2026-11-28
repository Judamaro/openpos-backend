// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>Spec 0.1 / D-07: money, quantities and rates travel as decimal strings in every integration event payload (webhooks and plugins read them).</summary>
public sealed class IntegrationEventPayloadTests
{
    [Fact]
    public void EventPayloads_Always_SerializeEveryDecimalWithAStringConverter()
    {
        var offenders = new List<string>();
        var payloadTypes = Architecture.Modules
            .Where(moduleAssembly => moduleAssembly.Layer == Layer.Contracts)
            .SelectMany(moduleAssembly => Architecture.SafeTypes(moduleAssembly.Assembly))
            .Where(type => type.GetCustomAttribute<OpenPos.SharedKernel.Events.IntegrationEventTypeAttribute>() is not null)
            .ToList();
        Assert.NotEmpty(payloadTypes);

        var visited = new HashSet<Type>();
        foreach (var payload in payloadTypes)
        {
            Scan(payload, visited, offenders);
        }

        Assert.True(offenders.Count == 0, $"Decimal properties without [MoneyString]/[QuantityString]/[RateString]: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void EventPayloads_Always_DeclareSchemaVersionOne()
    {
        var types = Architecture.Modules
            .Where(moduleAssembly => moduleAssembly.Layer == Layer.Contracts)
            .SelectMany(moduleAssembly => Architecture.SafeTypes(moduleAssembly.Assembly))
            .Select(type => type.GetCustomAttribute<OpenPos.SharedKernel.Events.IntegrationEventTypeAttribute>())
            .Where(attribute => attribute is not null);

        Assert.All(types, attribute => Assert.Equal(1, attribute!.SchemaVersion));
    }

    private static void Scan(Type type, HashSet<Type> visited, List<string> offenders)
    {
        if (!visited.Add(type))
        {
            return;
        }

        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            var propertyType = property.PropertyType;
            if (propertyType == typeof(decimal) || propertyType == typeof(decimal?))
            {
                if (property.GetCustomAttributes(inherit: true).OfType<System.Text.Json.Serialization.JsonConverterAttribute>().Any() is false)
                {
                    offenders.Add($"{type.Name}.{property.Name}");
                }

                continue;
            }

            if (propertyType == typeof(double) || propertyType == typeof(float) || propertyType == typeof(double?) || propertyType == typeof(float?))
            {
                offenders.Add($"{type.Name}.{property.Name} (floating point)");
                continue;
            }

            var element = propertyType.IsGenericType ? propertyType.GetGenericArguments()[0] : propertyType;
            if (element.Namespace is { } ns && ns.StartsWith("OpenPos.", StringComparison.Ordinal) && !element.IsEnum && element.IsClass)
            {
                Scan(element, visited, offenders);
            }
        }
    }
}
