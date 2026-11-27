// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Infrastructure;
using OpenPos.Modules.Customers.Application.Abstractions;
using OpenPos.Modules.Customers.Application.Customers;
using OpenPos.Modules.Customers.Application.Services;
using OpenPos.Modules.Customers.Contracts;
using OpenPos.Modules.Customers.Infrastructure.Endpoints;
using OpenPos.Modules.Customers.Infrastructure.Persistence;
using OpenPos.Modules.Customers.Infrastructure.Persistence.Repositories;
using OpenPos.Modules.Customers.Infrastructure.Services;
using OpenPos.Web.Modules;

namespace OpenPos.Modules.Customers.Infrastructure;

/// <summary>Installer of the Customers module (schema <c>customers</c>): customers, duplicates, consent and anonymization.</summary>
public sealed class CustomersModuleInstaller : IModuleInstaller
{
    public string Name => "Customers";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CustomersDbContext>(CustomersDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateCustomerCommand).Assembly);

        services.AddScoped<CustomerRepository>();
        services.AddScoped<ICustomerRepository>(sp => sp.GetRequiredService<CustomerRepository>());
        services.AddScoped<ICustomersUnitOfWork>(sp => sp.GetRequiredService<CustomerRepository>());
        services.AddScoped<CustomerInputNormalizer>();

        // Fiscal plugins register their own ICustomerDocumentValidator with a higher priority.
        services.AddSingleton<ICustomerDocumentValidator, ColombiaDocumentValidator>();
        services.AddSingleton<ICustomerDocumentValidator, GenericDocumentValidator>();

        // Public contract (shares the caller's transaction through IDbSession).
        services.AddScoped<ICustomerDirectory, CustomerDirectory>();

        services.AddSingleton<IExceptionMapper, CustomersUniqueViolationMapper>();
    }

    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<CustomersDbContext>("Customers", 140, CustomersDbContext.SchemaName);

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapCustomerEndpoints();
}
