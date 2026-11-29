// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Modules;

/// <summary>Host-side helpers that compose a list of <see cref="IModuleInstaller"/>.</summary>
public static class ModuleInstallerExtensions
{
    /// <summary>Registers the services and migrators of every module.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="modules">The modules composed by the host.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddModules(this IServiceCollection services, IConfiguration configuration, IEnumerable<IModuleInstaller> modules)
    {
        foreach (var module in modules)
        {
            module.AddServices(services, configuration);
            module.RegisterMigrators(services);
        }

        return services;
    }

    /// <summary>Maps the endpoints of every module under a shared route group.</summary>
    /// <param name="endpoints">The route builder to map into.</param>
    /// <param name="modules">The modules composed by the host.</param>
    /// <param name="prefix">The route prefix of the group (the API version prefix).</param>
    public static void MapModuleEndpoints(this IEndpointRouteBuilder endpoints, IEnumerable<IModuleInstaller> modules, string prefix = "/api/v1")
    {
        var group = endpoints.MapGroup(prefix);
        foreach (var module in modules)
        {
            module.MapEndpoints(group);
        }
    }
}
