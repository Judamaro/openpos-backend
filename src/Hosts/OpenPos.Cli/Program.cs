// SPDX-License-Identifier: AGPL-3.0-or-later
using System.CommandLine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Infrastructure;
using OpenPos.Infrastructure.Logging;
using OpenPos.Infrastructure.Migrations;
using OpenPos.Modules.Cash.Infrastructure;
using OpenPos.Modules.Catalog.Infrastructure;
using OpenPos.Modules.Customers.Infrastructure;
using OpenPos.Modules.Identity.Infrastructure;
using OpenPos.Modules.Inventory.Infrastructure;
using OpenPos.Modules.Organization.Infrastructure;
using OpenPos.Modules.Platform.Infrastructure;
using OpenPos.Modules.Sales.Infrastructure;
using OpenPos.Web.Modules;

// Same module list as the hosts (migrations of every module must be known to the CLI).
IModuleInstaller[] modules = [new PlatformModuleInstaller(), new OrganizationModuleInstaller(), new IdentityModuleInstaller(), new CatalogModuleInstaller(), new InventoryModuleInstaller(), new CashModuleInstaller(), new CustomersModuleInstaller(), new SalesModuleInstaller()];

var root = new RootCommand("OpenPOS command line: operational tasks for self-hosters.");

var migrate = new Command("migrate", "Applies pending database migrations of every module (takes the migration advisory lock).");
migrate.SetAction(async (_, cancellationToken) =>
{
    var configuration = new ConfigurationBuilder()
        .AddJsonFile("appsettings.json", optional: true)
        .AddEnvironmentVariables()
        .Build();

    var services = new ServiceCollection();
    services.AddOpenPosLogging(configuration);
    services.AddOpenPosInfrastructure(configuration);
    services.AddModules(configuration, modules);

    await using var provider = services.BuildServiceProvider();
    await provider.GetRequiredService<MigrationRunner>().MigrateAsync(cancellationToken);
    Console.WriteLine("Migrations applied.");
    return 0;
});
root.Subcommands.Add(migrate);

// `backup` and `restore` arrive with phase F7 (SEG-02).
return await root.Parse(args).InvokeAsync();
