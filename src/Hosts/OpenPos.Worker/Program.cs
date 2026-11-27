// SPDX-License-Identifier: AGPL-3.0-or-later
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

// Same module list as the API host: the worker dispatches the outbox to handlers registered by the modules.
IModuleInstaller[] modules = [new PlatformModuleInstaller(), new OrganizationModuleInstaller(), new IdentityModuleInstaller(), new CatalogModuleInstaller(), new InventoryModuleInstaller(), new CashModuleInstaller(), new CustomersModuleInstaller(), new SalesModuleInstaller()];

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddOpenPosLogging(builder.Configuration);
builder.Services.AddOpenPosInfrastructure(builder.Configuration);
builder.Services.AddModules(builder.Configuration, modules);
builder.Services.AddOpenPosBackgroundServices();

var host = builder.Build();

if (host.Services.GetRequiredService<IConfiguration>().GetValue("Database:MigrateOnStartup", true))
{
    await host.Services.GetRequiredService<MigrationRunner>().MigrateAsync();
}

await host.RunAsync();
