// SPDX-License-Identifier: AGPL-3.0-or-later

// Same module list as the API host: the worker dispatches the outbox to handlers registered by the modules.
IModuleInstaller[] modules = [new PlatformModuleInstaller(), new OrganizationModuleInstaller(), new IdentityModuleInstaller(), new CatalogModuleInstaller(), new InventoryModuleInstaller(), new CashModuleInstaller(), new CustomersModuleInstaller(), new PurchasingModuleInstaller(), new SalesModuleInstaller(), new ReportingModuleInstaller(), new IntegrationsModuleInstaller(), new SyncModuleInstaller()];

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
