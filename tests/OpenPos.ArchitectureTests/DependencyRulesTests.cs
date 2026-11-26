// SPDX-License-Identifier: AGPL-3.0-or-later
using NetArchTest.Rules;

namespace OpenPos.ArchitectureTests;

/// <summary>Dependency rules of implementation-plan §3, applied to every <c>OpenPos.Modules.*</c> assembly found at run time.</summary>
public sealed class DependencyRulesTests
{
    private static readonly string[] InfrastructureNamespaces =
        ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Dapper", "Npgsql"];

    private static void ShouldNotReference(ModuleAssembly assembly, IEnumerable<string> offenders, string rule)
    {
        var list = offenders.Distinct().ToList();
        list.ShouldBeEmpty($"{assembly.Name} breaks the rule '{rule}' by referencing: {string.Join(", ", list)}");
    }

    [Fact]
    public void At_least_the_Platform_module_is_discovered() => Architecture.ModuleNames.ShouldContain("Platform");

    [Fact]
    public void Every_module_is_made_of_the_four_projects()
    {
        foreach (var module in Architecture.ModuleNames)
        {
            // A module that so far only publishes its Contracts (e.g. Inventory before phase F3) is allowed: it is a placeholder for the port.
            var layers = Architecture.Modules.Where(m => m.Module == module).Select(m => m.Layer).ToList();
            if (layers.SequenceEqual([Layer.Contracts]))
            {
                continue;
            }

            Architecture.Modules.Where(m => m.Module == module).Select(m => m.Layer).Order()
                .ShouldBe(Enum.GetValues<Layer>().Order(), $"module {module} must have Domain, Application, Contracts and Infrastructure projects");
        }
    }

    [Fact]
    public void Domain_references_only_the_shared_kernel_and_no_infrastructure_libraries()
    {
        foreach (var domain in Architecture.Modules.Where(m => m.Layer == Layer.Domain))
        {
            ShouldNotReference(domain, Architecture.OpenPosReferences(domain.Assembly).Where(n => n != Architecture.SharedKernel), "Domain -> SharedKernel only");
            ShouldNotReference(domain, Architecture.ReferencesWithPrefix(domain.Assembly, InfrastructureNamespaces), "Domain is free of EF Core, ASP.NET, Dapper and Npgsql");

            var result = Types.InAssembly(domain.Assembly).ShouldNot().HaveDependencyOnAny(InfrastructureNamespaces).GetResult();
            result.IsSuccessful.ShouldBeTrue($"{domain.Name}: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void Application_depends_on_domain_abstractions_and_contracts_only()
    {
        foreach (var app in Architecture.Modules.Where(m => m.Layer == Layer.Application))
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
                Architecture.OpenPosReferences(app.Assembly).Where(n => !allowed.Contains(n) && !IsContracts(n)),
                "Application -> Domain, Application.Abstractions and Contracts of other modules");
            ShouldNotReference(app, Architecture.ReferencesWithPrefix(app.Assembly, InfrastructureNamespaces), "Application is persistence- and web-agnostic");
        }
    }

    [Fact]
    public void Contracts_reference_only_the_shared_kernel()
    {
        foreach (var contracts in Architecture.Modules.Where(m => m.Layer == Layer.Contracts))
        {
            ShouldNotReference(
                contracts,
                Architecture.OpenPosReferences(contracts.Assembly).Where(n => n != Architecture.SharedKernel),
                "Contracts -> SharedKernel only (DTOs, interfaces, integration events)");
            ShouldNotReference(contracts, Architecture.ReferencesWithPrefix(contracts.Assembly, InfrastructureNamespaces), "Contracts are plain types");
        }
    }

    [Fact]
    public void Infrastructure_may_use_its_own_module_the_building_blocks_and_other_modules_contracts()
    {
        foreach (var infrastructure in Architecture.Modules.Where(m => m.Layer == Layer.Infrastructure))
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
                Architecture.OpenPosReferences(infrastructure.Assembly).Where(n => !allowed.Contains(n) && !IsContracts(n)),
                "Infrastructure -> own Application/Domain, building blocks, Contracts of other modules");
        }
    }

    [Fact]
    public void A_module_never_references_the_internals_of_another_module()
    {
        foreach (var module in Architecture.Modules)
        {
            var offenders = Architecture.OpenPosReferences(module.Assembly)
                .Where(n => n.StartsWith("OpenPos.Modules.", StringComparison.Ordinal))
                .Where(n => !n.StartsWith($"OpenPos.Modules.{module.Module}.", StringComparison.Ordinal))
                .Where(n => !IsContracts(n));

            ShouldNotReference(module, offenders, "no module -> other module's Domain/Application/Infrastructure (use Contracts)");
        }
    }

    [Fact]
    public void Hosts_compose_modules_only_through_their_Infrastructure_project()
    {
        foreach (var host in Architecture.Hosts)
        {
            var offenders = Architecture.OpenPosReferences(host)
                .Where(n => n.StartsWith("OpenPos.Modules.", StringComparison.Ordinal) && !n.EndsWith(".Infrastructure", StringComparison.Ordinal))
                .ToList();
            offenders.ShouldBeEmpty($"{host.GetName().Name} must not reference {string.Join(", ", offenders)}");
        }
    }

    [Fact]
    public void Building_blocks_keep_their_layering()
    {
        References(Architecture.SharedKernel).ShouldBeEmpty("SharedKernel has no OpenPos dependencies");
        References(Architecture.Abstractions).ShouldBe([Architecture.SharedKernel]);

        var infrastructure = References(Architecture.InfrastructureBlock);
        infrastructure.ShouldNotContain(Architecture.WebBlock);
        infrastructure.ShouldNotContain(n => n.StartsWith("OpenPos.Modules.", StringComparison.Ordinal));

        var web = References(Architecture.WebBlock);
        web.ShouldNotContain(Architecture.InfrastructureBlock);
        web.ShouldNotContain(n => n.StartsWith("OpenPos.Modules.", StringComparison.Ordinal));

        static List<string> References(string name) => Architecture.OpenPosReferences(Architecture.BuildingBlocks.Single(a => a.GetName().Name == name)).Order().ToList();
    }

    [Fact]
    public void The_shared_kernel_has_no_third_party_dependencies()
    {
        var kernel = Architecture.BuildingBlocks.Single(a => a.GetName().Name == Architecture.SharedKernel);
        var offenders = kernel.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => !n.StartsWith("System", StringComparison.Ordinal) && n is not ("netstandard" or "mscorlib"));
        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Every_module_installer_is_listed_in_every_host()
    {
        var root = Architecture.RepositoryRoot();
        var programs = new[] { "OpenPos.Api", "OpenPos.Worker", "OpenPos.Cli" }
            .Select(host => (Host: host, Source: File.ReadAllText(Path.Combine(root, "src", "Hosts", host, "Program.cs"))))
            .ToList();

        foreach (var infrastructure in Architecture.Modules.Where(m => m.Layer == Layer.Infrastructure))
        {
            var installers = Architecture.SafeTypes(infrastructure.Assembly)
                .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(i => i.FullName == "OpenPos.Web.Modules.IModuleInstaller"))
                .ToList();

            installers.Count.ShouldBe(1, $"{infrastructure.Name} must expose exactly one IModuleInstaller");
            installers[0].IsSealed.ShouldBeTrue();

            foreach (var (host, source) in programs)
            {
                source.ShouldContain($"new {installers[0].Name}()", customMessage: $"{host}/Program.cs must register {installers[0].Name}");
            }
        }
    }

    private static bool IsContracts(string assemblyName) =>
        assemblyName.StartsWith("OpenPos.Modules.", StringComparison.Ordinal) && assemblyName.EndsWith(".Contracts", StringComparison.Ordinal);
}
