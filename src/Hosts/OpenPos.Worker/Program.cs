// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Infrastructure;
using OpenPos.Infrastructure.Logging;
using OpenPos.Infrastructure.Migrations;
using OpenPos.Modules.Platform.Infrastructure;
using OpenPos.Web.Modules;

// Same module list as the API host: the worker dispatches the outbox to handlers registered by the modules.
IModuleInstaller[] modules = [new PlatformModuleInstaller()];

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
