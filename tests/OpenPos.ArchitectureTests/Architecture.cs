// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Reflection;
using System.Text.RegularExpressions;

namespace OpenPos.ArchitectureTests;

public enum Layer
{
    Domain,
    Application,
    Contracts,
    Infrastructure,
}

/// <summary>One assembly of a business module: <c>OpenPos.Modules.&lt;Module&gt;.&lt;Layer&gt;</c>.</summary>
public sealed record ModuleAssembly(string Module, Layer Layer, Assembly Assembly)
{
    public string Name => Assembly.GetName().Name!;

    public string AssemblyNameOf(Layer layer) => $"OpenPos.Modules.{Module}.{layer}";
}

/// <summary>
/// Discovers every module assembly that ships with the API host. New modules are covered automatically: the tests
/// look at <c>OpenPos.Modules.*.dll</c> in the output folder (copied through the host project references).
/// </summary>
public static partial class Architecture
{
    public const string SharedKernel = "OpenPos.SharedKernel";
    public const string Abstractions = "OpenPos.Application.Abstractions";
    public const string InfrastructureBlock = "OpenPos.Infrastructure";
    public const string WebBlock = "OpenPos.Web";

    public static IReadOnlyList<ModuleAssembly> Modules { get; } = LoadModules();

    public static IEnumerable<string> ModuleNames => Modules.Select(m => m.Module).Distinct().Order();

    public static IReadOnlyList<Assembly> BuildingBlocks { get; } =
        new[] { SharedKernel, Abstractions, InfrastructureBlock, WebBlock }.Select(Load).ToList();

    public static IReadOnlyList<Assembly> Hosts { get; } =
        new[] { "OpenPos.Api", "OpenPos.Worker", "pos" }.Select(Load).ToList();

    public static IReadOnlyList<Assembly> AllOpenPosAssemblies { get; } =
        BuildingBlocks.Concat(Modules.Select(m => m.Assembly)).Concat(Hosts).ToList();

    public static IEnumerable<object[]> ModuleLayerData(Layer layer) =>
        Modules.Where(m => m.Layer == layer).Select(m => new object[] { m.Module });

    public static ModuleAssembly Get(string module, Layer layer) => Modules.Single(m => m.Module == module && m.Layer == layer);

    public static IEnumerable<string> OpenPosReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("OpenPos", StringComparison.Ordinal) || n == "pos");

    public static IEnumerable<string> ReferencesWithPrefix(Assembly assembly, params string[] prefixes) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => prefixes.Any(p => n.StartsWith(p, StringComparison.Ordinal)));

    public static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }

    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OpenPos.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("OpenPos.slnx not found above the test output folder.");
    }

    private static Assembly Load(string name) => Assembly.Load(name);

    private static List<ModuleAssembly> LoadModules()
    {
        var result = new List<ModuleAssembly>();
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "OpenPos.Modules.*.dll").Order())
        {
            var match = ModuleName().Match(Path.GetFileNameWithoutExtension(file));
            if (!match.Success)
            {
                throw new InvalidOperationException($"{Path.GetFileName(file)} does not follow OpenPos.Modules.<Module>.<Domain|Application|Contracts|Infrastructure>.");
            }

            result.Add(new ModuleAssembly(
                match.Groups["module"].Value,
                Enum.Parse<Layer>(match.Groups["layer"].Value),
                Assembly.LoadFrom(file)));
        }

        return result;
    }

    [GeneratedRegex(@"^OpenPos\.Modules\.(?<module>[A-Za-z0-9]+)\.(?<layer>Domain|Application|Contracts|Infrastructure)$")]
    private static partial Regex ModuleName();
}
