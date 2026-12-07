// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>The command line composes every module without the hosts' builder: `pos migrate` must resolve all their migrators.</summary>
public sealed class CliCompositionTests
{
    [Fact]
    public void CliServices_Always_ResolveTheMigratorOfEveryModule()
    {
        var installers = Architecture.Modules
            .Where(moduleAssembly => moduleAssembly.Layer == Layer.Infrastructure)
            .SelectMany(moduleAssembly => Architecture.SafeTypes(moduleAssembly.Assembly))
            .Where(type => typeof(IModuleInstaller).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .Select(type => (IModuleInstaller)Activator.CreateInstance(type)!)
            .ToArray();
        Assert.NotEmpty(installers);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=openpos;Username=openpos;Password=unused",
            })
            .Build();
        var build = Architecture.Hosts.Single(assembly => assembly.GetName().Name == "pos")
            .GetType("OpenPos.Cli.CliServices", throwOnError: true)!
            .GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, [typeof(IModuleInstaller[]), typeof(IConfiguration)])!;

        using var provider = (ServiceProvider)build.Invoke(null, [installers, configuration])!;

        Assert.NotNull(provider.GetRequiredService<MigrationRunner>());
        Assert.Equal(installers.Length, provider.GetServices<IModuleMigrator>().Count());
    }
}
