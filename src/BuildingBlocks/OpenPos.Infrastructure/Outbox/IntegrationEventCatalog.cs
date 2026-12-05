// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Outbox;

/// <summary>
/// Builds the event catalog by reflection over the <c>OpenPos.Modules.*.Contracts</c> assemblies reachable from the loaded module assemblies
/// (the references are followed, so a Contracts assembly nobody touched yet is still found).
/// </summary>
internal sealed class IntegrationEventCatalog : IIntegrationEventCatalog
{
    private readonly Lazy<(IReadOnlyList<IntegrationEventDescriptor> Types, Dictionary<string, IntegrationEventDescriptor> ByName)> _catalog = new(Build);

    /// <inheritdoc />
    public IReadOnlyList<IntegrationEventDescriptor> Types => _catalog.Value.Types;

    /// <inheritdoc />
    public IntegrationEventDescriptor? Find(string type) => _catalog.Value.ByName.GetValueOrDefault(type);

    private static (IReadOnlyList<IntegrationEventDescriptor>, Dictionary<string, IntegrationEventDescriptor>) Build()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var contracts = new List<Assembly>();
        var pending = new Queue<Assembly>(AppDomain.CurrentDomain.GetAssemblies().Where(IsModuleAssembly));
        while (pending.Count > 0)
        {
            var assembly = pending.Dequeue();
            if (!seen.Add(assembly.GetName().Name!))
            {
                continue;
            }

            if (assembly.GetName().Name!.EndsWith(".Contracts", StringComparison.Ordinal))
            {
                contracts.Add(assembly);
            }

            foreach (var reference in assembly.GetReferencedAssemblies().Where(name => name.Name!.StartsWith("OpenPos.Modules.", StringComparison.Ordinal)))
            {
                try
                {
                    pending.Enqueue(Assembly.Load(reference));
                }
                catch (IOException)
                {
                    // A reference that cannot be loaded cannot publish events either.
                }
            }
        }

        var descriptors = new Dictionary<string, IntegrationEventDescriptor>(StringComparer.Ordinal);
        foreach (var assembly in contracts)
        {
            foreach (var type in SafeTypes(assembly))
            {
                if (type.GetCustomAttribute<IntegrationEventTypeAttribute>() is { } attribute)
                {
                    descriptors[attribute.Type] = new IntegrationEventDescriptor(attribute.Type, attribute.SchemaVersion);
                }
            }
        }

        return ([.. descriptors.Values.OrderBy(descriptor => descriptor.Type, StringComparer.Ordinal)], descriptors);
    }

    private static bool IsModuleAssembly(Assembly assembly) =>
        !assembly.IsDynamic && assembly.GetName().Name!.StartsWith("OpenPos.Modules.", StringComparison.Ordinal);

    private static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type is not null)!;
        }
    }
}
