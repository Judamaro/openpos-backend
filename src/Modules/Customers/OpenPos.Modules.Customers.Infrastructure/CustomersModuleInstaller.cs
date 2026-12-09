// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure;

/// <summary>Installer of the Customers module (schema <c>customers</c>): customers, duplicates, consent and anonymization.</summary>
public sealed class CustomersModuleInstaller : IModuleInstaller
{
    /// <summary>Gets the name.</summary>
    public string Name => "Customers";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CustomersDbContext>(CustomersDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(CreateCustomerCommand).Assembly);
        services.AddHandlersFromAssembly(typeof(CustomersModuleInstaller).Assembly);

        services.AddScoped<CustomerRepository>();
        services.AddScoped<ICustomerRepository>(provider => provider.GetRequiredService<CustomerRepository>());
        services.AddScoped<ICustomersUnitOfWork>(provider => provider.GetRequiredService<CustomerRepository>());
        services.AddScoped<CustomerInputNormalizer>();

        // CLI-02: stats maintained by the consumers of sale.completed / sale.voided, read side and the nightly verification.
        services.AddScoped<CustomerStatsStore>();
        services.AddScoped<ICustomerStatsReader, CustomerStatsReader>();
        services.AddScoped<CustomerStatsVerifier>();
        services.AddScheduledJob<CustomerStatsVerificationJob>();

        // Fiscal plugins register their own ICustomerDocumentValidator with a higher priority.
        services.AddSingleton<ICustomerDocumentValidator, ColombiaDocumentValidator>();
        services.AddSingleton<ICustomerDocumentValidator, GenericDocumentValidator>();

        // CLI-04: credit accounts; Sales charges and reverses through the public ledger contract inside its own transaction.
        services.AddScoped<ICustomerCreditRepository, CustomerCreditRepository>();
        services.AddScoped<ICustomerCreditLedger, CustomerCreditLedgerService>();

        // CLI-03: loyalty points; Sales earns, redeems and reverses through the public ledger contract inside its own transaction.
        services.AddScoped<ILoyaltyRepository, LoyaltyRepository>();
        services.AddScoped<ICustomerLoyaltyLedger, LoyaltyLedgerService>();

        // Public contract (shares the caller's transaction through IDbSession).
        services.AddScoped<ICustomerDirectory, CustomerDirectory>();

        // OFF-02: the offline sync applies the customers a terminal created and pulls the changed ones.
        services.AddScoped<ICustomerSyncApplier, CustomerSyncApplier>();
        services.AddScoped<ICustomerChangeFeed, CustomerChangeFeed>();

        // OFF-03: the resolution of a duplicate customer conflict merges or completes the customer created offline.
        services.AddScoped<ICustomerMerge, CustomerMergeService>();

        services.AddSingleton<IExceptionMapper, CustomersUniqueViolationMapper>();
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddModuleMigrator<CustomersDbContext>("Customers", 140, CustomersDbContext.SchemaName);

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapCustomerEndpoints();
}
