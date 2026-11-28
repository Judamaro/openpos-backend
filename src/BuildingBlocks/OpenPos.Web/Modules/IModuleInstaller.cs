// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Modules;

/// <summary>
/// Entry point of a module. Adding a module means: create its four projects, implement this interface, and add the
/// installer to the host lists (Api, Worker, Cli).
/// </summary>
public interface IModuleInstaller
{
    /// <summary>Gets the module name, used for diagnostics.</summary>
    string Name { get; }

    /// <summary>Registers handlers, validators, DbContext, repositories, jobs and gateways of the module.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configuration">The application configuration.</param>
    void AddServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>Registers the module's <c>IModuleMigrator</c> so startup (and <c>pos migrate</c>) applies its migrations.</summary>
    /// <param name="services">The service collection to register into.</param>
    void RegisterMigrators(IServiceCollection services);

    /// <summary>Maps the module's endpoints under the group that already carries the <c>/api/v1</c> prefix.</summary>
    /// <param name="endpoints">The route group to map endpoints into.</param>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
