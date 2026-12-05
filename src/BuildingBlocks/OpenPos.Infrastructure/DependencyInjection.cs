// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure;

/// <summary>Service registration extensions of the infrastructure building block, consumed by the hosts and by every module.</summary>
public static class DependencyInjection
{
    /// <summary>Registers the common building blocks (data session, dispatcher pipeline, outbox, idempotency, audit, hashing).</summary>
    /// <param name="services">The service collection to extend.</param>
    /// <param name="configuration">Application configuration; <c>ConnectionStrings:Default</c> is mandatory.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    /// <exception cref="InvalidOperationException"><c>ConnectionStrings:Default</c> is missing or blank.</exception>
    public static IServiceCollection AddOpenPosInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Default is not configured (set ConnectionStrings__Default).");
        }

        // Dapper reads snake_case columns into PascalCase properties (legal_name into LegalName).
        Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

        services.AddSingleton(new DatabaseSettings(connectionString, configuration.GetConnectionString("Migrations"), configuration["Database:AppRolePassword"]));
        services.AddSingleton(NpgsqlDataSource.Create(connectionString));
        services.AddSingleton(TimeProvider.System);
        services.TryAddSingleton<IClock, SystemClock>();

        services.AddOptions<PasswordHashingOptions>().Bind(configuration.GetSection(PasswordHashingOptions.Section)).ValidateDataAnnotations();
        services.AddOptions<OutboxOptions>().Bind(configuration.GetSection(OutboxOptions.Section)).ValidateDataAnnotations();

        // Unit of work: one connection + transaction per scope, shared by every DbContext and Dapper.
        services.AddScoped<DbSession>();
        services.AddScoped<IDbSession>(provider => provider.GetRequiredService<DbSession>());
        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<DbSession>());
        services.AddScoped<ModuleDbContextServices>();
        services.TryAddScoped<ICurrentActor, BackgroundActor>();

        // Dispatcher and decorator pipeline (order matters: first registered is outermost).
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(LoggingDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(PermissionDenialDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(ValidationDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(SensitiveDataDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(IdempotencyDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(TransactionDecorator<,>));

        // Platform ports implemented over platform.* tables.
        _ = GetRegistry(services);
        services.AddSingleton<IIntegrationEventCatalog, IntegrationEventCatalog>();
        services.AddScoped<IEventBus, OutboxEventBus>();
        services.AddSingleton<IOutboxProcessor, OutboxProcessor>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IPermissionDenialAuditor, PermissionDenialAuditor>();
        services.AddSingleton<IAuditChainVerifier, AuditChainVerifier>();
        services.AddSingleton<ITabularExporter, TabularExporter>();

        // Security primitives.
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenHasher, TokenHasher>();
        services.AddSingleton<ISecureTokenGenerator, SecureTokenGenerator>();

        // Hosts that never issue tokens (worker, CLI) still compose the Identity handlers; AddOpenPosJwt replaces this placeholder.
        services.TryAddSingleton<IJwtTokenService, JwtNotConfigured>();
        services.AddScoped<IPermissionEvaluator, PermissionEvaluator>();
        services.AddSingleton<ISensitivePermissionCatalog, SensitivePermissionCatalog>();
        services.AddSingleton<IExceptionMapper, ConcurrencyExceptionMapper>();

        services.AddSingleton<MigrationRunner>();
        return services;
    }

    /// <summary>JWT access tokens. Needs <c>Jwt:SigningKey</c>; only hosts that authenticate requests call this.</summary>
    /// <param name="services">The service collection to extend.</param>
    /// <param name="configuration">Application configuration holding the <c>Jwt</c> section.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddOpenPosJwt(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<JwtTokenService>();
        services.AddSingleton<IJwtTokenService>(provider => provider.GetRequiredService<JwtTokenService>());
        return services;
    }

    /// <summary>Registers a module DbContext bound to the shared <see cref="IDbSession"/> connection.</summary>
    /// <typeparam name="TContext">The module DbContext type.</typeparam>
    /// <param name="services">The service collection to extend.</param>
    /// <param name="schema">PostgreSQL schema owned by the module (also hosts its migrations history table).</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string schema)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((provider, builder) =>
            ModuleDbContextOptions.Configure(builder, schema, provider.GetRequiredService<IDbSession>().Connection));
        return services;
    }

    /// <summary>Registers the migrator of a module so the startup runner (and <c>pos migrate</c>) applies its migrations.</summary>
    /// <typeparam name="TContext">The module DbContext type.</typeparam>
    /// <param name="services">The service collection to extend.</param>
    /// <param name="module">Module name, used for logging and as tie-breaker of the migration order.</param>
    /// <param name="order">Position of the module in the migration sequence.</param>
    /// <param name="schema">PostgreSQL schema owned by the module.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddModuleMigrator<TContext>(this IServiceCollection services, string module, int order, string schema)
        where TContext : ModuleDbContext
    {
        services.AddSingleton<IModuleMigrator>(new EfModuleMigrator<TContext>(module, order, schema));
        return services;
    }

    /// <summary>Registers command/query/event handlers and FluentValidation validators found in <paramref name="assembly"/>.</summary>
    /// <param name="services">The service collection to extend.</param>
    /// <param name="assembly">Assembly to scan; internal handlers and validators are included.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddHandlersFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        var registry = GetRegistry(services);
        foreach (var type in assembly.GetTypes().Where(candidate => candidate is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
        {
            foreach (var contract in type.GetInterfaces().Where(candidate => candidate.IsGenericType))
            {
                var definition = contract.GetGenericTypeDefinition();
                if (definition == typeof(ICommandHandler<,>) || definition == typeof(IQueryHandler<,>))
                {
                    services.AddScoped(contract, type);
                }
                else if (definition == typeof(ICommandHandler<>))
                {
                    var command = contract.GetGenericArguments()[0];
                    services.AddScoped(contract, type);
                    services.AddScoped(
                        typeof(ICommandHandler<,>).MakeGenericType(command, typeof(Unit)),
                        typeof(UnitCommandHandlerAdapter<>).MakeGenericType(command));
                }
                else if (definition == typeof(IIntegrationEventHandler<>))
                {
                    registry.Register(contract.GetGenericArguments()[0]);
                    services.AddScoped(contract, type);
                }
            }
        }

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped, includeInternalTypes: true);
        return services;
    }

    /// <summary>Registers a scheduled job that the worker's <see cref="ScheduledJobRunner"/> executes on its schedule.</summary>
    /// <typeparam name="TJob">The job implementation.</typeparam>
    /// <param name="services">The service collection to extend.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddScheduledJob<TJob>(this IServiceCollection services)
        where TJob : class, IScheduledJob
    {
        services.AddScoped<IScheduledJob, TJob>();
        return services;
    }

    /// <summary>Registers a loop that the worker host runs continuously (see <see cref="IWorkerLoop"/>).</summary>
    /// <typeparam name="TLoop">The loop implementation (a singleton: it opens its own scopes).</typeparam>
    /// <param name="services">The service collection to extend.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddWorkerLoop<TLoop>(this IServiceCollection services)
        where TLoop : class, IWorkerLoop
    {
        services.AddSingleton<IWorkerLoop, TLoop>();
        return services;
    }

    /// <summary>Hosted services of the worker: outbox dispatch loop, the module loops and the scheduled-job runner.</summary>
    /// <param name="services">The service collection to extend.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddOpenPosBackgroundServices(this IServiceCollection services)
    {
        services.AddHostedService<OutboxDispatcherService>();
        services.AddHostedService<WorkerLoopRunner>();
        services.AddHostedService<ScheduledJobRunner>();
        return services;
    }

    private static IntegrationEventTypeRegistry GetRegistry(IServiceCollection services)
    {
        var existing = services.FirstOrDefault(descriptor => descriptor.ServiceType == typeof(IntegrationEventTypeRegistry))?.ImplementationInstance as IntegrationEventTypeRegistry;
        if (existing is not null)
        {
            return existing;
        }

        // One shared instance so handler scanning and the processor agree.
        var registry = new IntegrationEventTypeRegistry();
        services.AddSingleton(registry);
        return registry;
    }
}
