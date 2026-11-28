// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>Dependency rules of implementation-plan §3, applied to every <c>OpenPos.Modules.*</c> assembly found at run time.</summary>
public sealed class DependencyRulesTests
{
    private static readonly string[] InfrastructureNamespaces =
        ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Dapper", "Npgsql"];

    private static void ShouldNotReference(ModuleAssembly assembly, IEnumerable<string> offenders, string rule)
    {
        var list = offenders.Distinct().ToList();
        Assert.True(!list.Any(), $"{assembly.Name} breaks the rule '{rule}' by referencing: {string.Join(", ", list)}");
    }

    [Fact]
    public void ModuleNames_Always_IncludePlatformModule() => Assert.Contains("Platform", Architecture.ModuleNames);

    [Fact]
    public void Modules_Always_AreMadeOfTheFourLayerProjects()
    {
        foreach (var module in Architecture.ModuleNames)
        {
            // A module that so far only publishes its Contracts (e.g. Inventory before phase F3) is allowed: it is a placeholder for the port.
            var layers = Architecture.Modules.Where(moduleAssembly => moduleAssembly.Module == module).Select(moduleAssembly => moduleAssembly.Layer).ToList();
            if (layers.SequenceEqual([Layer.Contracts]))
            {
                continue;
            }

            Assert.True(Enum.GetValues<Layer>().Order().SequenceEqual(Architecture.Modules.Where(moduleAssembly => moduleAssembly.Module == module).Select(moduleAssembly => moduleAssembly.Layer).Order()), $"module {module} must have Domain, Application, Contracts and Infrastructure projects");
        }
    }

    [Fact]
    public void DomainAssemblies_Always_ReferenceOnlySharedKernel()
    {
        foreach (var domain in Architecture.Modules.Where(moduleAssembly => moduleAssembly.Layer == Layer.Domain))
        {
            ShouldNotReference(domain, Architecture.OpenPosReferences(domain.Assembly).Where(name => name != Architecture.SharedKernel), "Domain -> SharedKernel only");
            ShouldNotReference(domain, Architecture.ReferencesWithPrefix(domain.Assembly, InfrastructureNamespaces), "Domain is free of EF Core, ASP.NET, Dapper and Npgsql");

            var result = Types.InAssembly(domain.Assembly).ShouldNot().HaveDependencyOnAny(InfrastructureNamespaces).GetResult();
            Assert.True(result.IsSuccessful, $"{domain.Name}: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void ApplicationAssemblies_Always_DependOnDomainAbstractionsAndContractsOnly()
    {
        foreach (var app in Architecture.Modules.Where(moduleAssembly => moduleAssembly.Layer == Layer.Application))
        {
            var allowed = new HashSet<string>
            {
                Architecture.SharedKernel,
                Architecture.Abstractions,
                app.AssemblyNameOf(Layer.Domain),
                app.AssemblyNameOf(Layer.Contracts),
            };

            ShouldNotReference(
                app,
                Architecture.OpenPosReferences(app.Assembly).Where(name => !allowed.Contains(name) && !IsContracts(name)),
                "Application -> Domain, Application.Abstractions and Contracts of other modules");
            ShouldNotReference(app, Architecture.ReferencesWithPrefix(app.Assembly, InfrastructureNamespaces), "Application is persistence- and web-agnostic");
        }
    }

    [Fact]
    public void ContractsAssemblies_Always_ReferenceOnlySharedKernel()
    {
        foreach (var contracts in Architecture.Modules.Where(moduleAssembly => moduleAssembly.Layer == Layer.Contracts))
        {
            ShouldNotReference(
                contracts,
                Architecture.OpenPosReferences(contracts.Assembly).Where(name => name != Architecture.SharedKernel),
                "Contracts -> SharedKernel only (DTOs, interfaces, integration events)");
            ShouldNotReference(contracts, Architecture.ReferencesWithPrefix(contracts.Assembly, InfrastructureNamespaces), "Contracts are plain types");
        }
    }

    [Fact]
    public void InfrastructureAssemblies_Always_UseOnlyOwnModuleBuildingBlocksAndOtherContracts()
    {
        foreach (var infrastructure in Architecture.Modules.Where(moduleAssembly => moduleAssembly.Layer == Layer.Infrastructure))
        {
            var allowed = new HashSet<string>
            {
                Architecture.SharedKernel,
                Architecture.Abstractions,
                Architecture.InfrastructureBlock,
                Architecture.WebBlock,
                infrastructure.AssemblyNameOf(Layer.Domain),
                infrastructure.AssemblyNameOf(Layer.Application),
                infrastructure.AssemblyNameOf(Layer.Contracts),
            };

            ShouldNotReference(
                infrastructure,
                Architecture.OpenPosReferences(infrastructure.Assembly).Where(name => !allowed.Contains(name) && !IsContracts(name)),
                "Infrastructure -> own Application/Domain, building blocks, Contracts of other modules");
        }
    }

    [Fact]
    public void Modules_Always_NeverReferenceInternalsOfAnotherModule()
    {
        foreach (var module in Architecture.Modules)
        {
            var offenders = Architecture.OpenPosReferences(module.Assembly)
                .Where(name => name.StartsWith("OpenPos.Modules.", StringComparison.Ordinal))
                .Where(name => !name.StartsWith($"OpenPos.Modules.{module.Module}.", StringComparison.Ordinal))
                .Where(name => !IsContracts(name));

            ShouldNotReference(module, offenders, "no module -> other module's Domain/Application/Infrastructure (use Contracts)");
        }
    }

    [Fact]
    public void Hosts_Always_ComposeModulesThroughInfrastructureProjectOnly()
    {
        foreach (var host in Architecture.Hosts)
        {
            var offenders = Architecture.OpenPosReferences(host)
                .Where(name => name.StartsWith("OpenPos.Modules.", StringComparison.Ordinal) && !name.EndsWith(".Infrastructure", StringComparison.Ordinal))
                .ToList();
            Assert.True(!offenders.Any(), $"{host.GetName().Name} must not reference {string.Join(", ", offenders)}");
        }
    }

    [Fact]
    public void BuildingBlocks_Always_KeepTheirLayering()
    {
        Assert.True(!(References(Architecture.SharedKernel)).Any(), "SharedKernel has no OpenPos dependencies");
        Assert.Equal(new[] { Architecture.SharedKernel }, References(Architecture.Abstractions));

        var infrastructure = References(Architecture.InfrastructureBlock);
        Assert.DoesNotContain(Architecture.WebBlock, infrastructure);
        Assert.DoesNotContain(infrastructure, name => name.StartsWith("OpenPos.Modules.", StringComparison.Ordinal));

        var web = References(Architecture.WebBlock);
        Assert.DoesNotContain(Architecture.InfrastructureBlock, web);
        Assert.DoesNotContain(web, name => name.StartsWith("OpenPos.Modules.", StringComparison.Ordinal));

        static List<string> References(string name) => Architecture.OpenPosReferences(Architecture.BuildingBlocks.Single(assembly => assembly.GetName().Name == name)).Order().ToList();
    }

    [Fact]
    public void SharedKernel_Always_HasNoThirdPartyDependencies()
    {
        var kernel = Architecture.BuildingBlocks.Single(assembly => assembly.GetName().Name == Architecture.SharedKernel);
        var offenders = kernel.GetReferencedAssemblies().Select(assembly => assembly.Name!)
            .Where(name => !name.StartsWith("System", StringComparison.Ordinal) && name is not ("netstandard" or "mscorlib"));
        Assert.Empty(offenders);
    }

    [Fact]
    public void ModuleInstallers_Always_AreListedInEveryHost()
    {
        var root = Architecture.RepositoryRoot();
        var programs = new[] { "OpenPos.Api", "OpenPos.Worker", "OpenPos.Cli" }
            .Select(host => (Host: host, Source: File.ReadAllText(Path.Combine(root, "src", "Hosts", host, "Program.cs"))))
            .ToList();

        foreach (var infrastructure in Architecture.Modules.Where(moduleAssembly => moduleAssembly.Layer == Layer.Infrastructure))
        {
            var installers = Architecture.SafeTypes(infrastructure.Assembly)
                .Where(type => type is { IsClass: true, IsAbstract: false } && type.GetInterfaces().Any(interfaceType => interfaceType.FullName == "OpenPos.Web.Modules.IModuleInstaller"))
                .ToList();

            Assert.True(1 == installers.Count, $"{infrastructure.Name} must expose exactly one IModuleInstaller");
            Assert.True(installers[0].IsSealed);

            foreach (var (host, source) in programs)
            {
                Assert.True(source.Contains($"new {installers[0].Name}()"), $"{host}/Program.cs must register {installers[0].Name}");
            }
        }
    }

    private static bool IsContracts(string assemblyName) =>
        assemblyName.StartsWith("OpenPos.Modules.", StringComparison.Ordinal) && assemblyName.EndsWith(".Contracts", StringComparison.Ordinal);
}
