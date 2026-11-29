// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Cli;

/// <summary>Composition of the services the command line needs: the same modules as the hosts, without HTTP, so every command works while the API is down.</summary>
internal static class CliServices
{
    /// <summary>Builds the service provider from <c>appsettings.json</c> (optional) and the environment variables.</summary>
    /// <param name="modules">The modules to compose (the same list as the API and the worker host).</param>
    /// <returns>The provider; the caller disposes it.</returns>
    public static ServiceProvider Build(IModuleInstaller[] modules)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var services = new ServiceCollection();
        services.AddOpenPosLogging(configuration);
        services.AddOpenPosInfrastructure(configuration);
        services.AddModules(configuration, modules);
        return services.BuildServiceProvider();
    }
}
