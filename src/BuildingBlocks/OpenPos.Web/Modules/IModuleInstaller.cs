// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace OpenPos.Web.Modules;

/// <summary>
/// Entry point of a module. Adding a module means: create its four projects, implement this interface, and add the
/// installer to the host lists (Api, Worker, Cli).
/// </summary>
public interface IModuleInstaller
{
    string Name { get; }

    /// <summary>Registers handlers, validators, DbContext, repositories, jobs and gateways of the module.</summary>
    void AddServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>Registers the module's <c>IModuleMigrator</c> so startup (and <c>pos migrate</c>) applies its migrations.</summary>
    void RegisterMigrators(IServiceCollection services);

    /// <summary>Maps the module's endpoints under the group that already carries the <c>/api/v1</c> prefix.</summary>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}

public static class ModuleInstallerExtensions
{
    public static IServiceCollection AddModules(this IServiceCollection services, IConfiguration configuration, IEnumerable<IModuleInstaller> modules)
    {
        foreach (var module in modules)
        {
            module.AddServices(services, configuration);
            module.RegisterMigrators(services);
        }

        return services;
    }

    public static void MapModuleEndpoints(this IEndpointRouteBuilder endpoints, IEnumerable<IModuleInstaller> modules, string prefix = "/api/v1")
    {
        var group = endpoints.MapGroup(prefix);
        foreach (var module in modules)
        {
            module.MapEndpoints(group);
        }
    }
}
