// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Reflection;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Application.Abstractions.Events;
using OpenPos.SharedKernel.Events;
using OpenPos.Application.Abstractions.Idempotency;
using OpenPos.Application.Abstractions.Jobs;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Reporting;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure.Auditing;
using OpenPos.Infrastructure.Background;
using OpenPos.Infrastructure.Idempotency;
using OpenPos.Infrastructure.Messaging;
using OpenPos.Infrastructure.Migrations;
using OpenPos.Infrastructure.Options;
using OpenPos.Infrastructure.Outbox;
using OpenPos.Infrastructure.Reporting;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Infrastructure.Security;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers the common building blocks (data session, dispatcher pipeline, outbox, idempotency, audit, hashing).</summary>
    public static IServiceCollection AddOpenPosInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Default is not configured (set ConnectionStrings__Default).");
        }

        // Dapper reads snake_case columns into PascalCase properties (legal_name into LegalName).
        Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

        services.AddSingleton(new DatabaseSettings(connectionString, configuration.GetConnectionString("Migrations")));
        services.AddSingleton(NpgsqlDataSource.Create(connectionString));
        services.AddSingleton(TimeProvider.System);
        services.TryAddSingleton<IClock, SystemClock>();

        services.AddOptions<PasswordHashingOptions>().Bind(configuration.GetSection(PasswordHashingOptions.Section)).ValidateDataAnnotations();
        services.AddOptions<OutboxOptions>().Bind(configuration.GetSection(OutboxOptions.Section)).ValidateDataAnnotations();

        // Unit of work: one connection + transaction per scope, shared by every DbContext and Dapper.
        services.AddScoped<DbSession>();
        services.AddScoped<IDbSession>(sp => sp.GetRequiredService<DbSession>());
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<DbSession>());
        services.AddScoped<ModuleDbContextServices>();
        services.TryAddScoped<ICurrentActor, BackgroundActor>();

        // Dispatcher and decorator pipeline (order matters: first registered is outermost).
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(LoggingDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(ValidationDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(SensitiveDataDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(IdempotencyDecorator<,>));
        services.AddScoped(typeof(IPipelineDecorator<,>), typeof(TransactionDecorator<,>));

        // Platform ports implemented over platform.* tables.
        _ = GetRegistry(services);
        services.AddScoped<IEventBus, OutboxEventBus>();
        services.AddSingleton<IOutboxProcessor, OutboxProcessor>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<IAuditLog, AuditLog>();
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
    public static IServiceCollection AddOpenPosJwt(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<JwtTokenService>();
        services.AddSingleton<IJwtTokenService>(sp => sp.GetRequiredService<JwtTokenService>());
        return services;
    }

    /// <summary>Registers a module DbContext bound to the shared <see cref="IDbSession"/> connection.</summary>
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string schema)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((sp, builder) =>
            ModuleDbContextOptions.Configure(builder, schema, sp.GetRequiredService<IDbSession>().Connection));
        return services;
    }

    /// <summary>Registers the migrator of a module so the startup runner (and <c>pos migrate</c>) applies its migrations.</summary>
    public static IServiceCollection AddModuleMigrator<TContext>(this IServiceCollection services, string module, int order, string schema)
        where TContext : ModuleDbContext
    {
        services.AddSingleton<IModuleMigrator>(new EfModuleMigrator<TContext>(module, order, schema));
        return services;
    }

    /// <summary>Registers command/query/event handlers and FluentValidation validators found in <paramref name="assembly"/>.</summary>
    public static IServiceCollection AddHandlersFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        var registry = GetRegistry(services);
        foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
        {
            foreach (var iface in type.GetInterfaces().Where(i => i.IsGenericType))
            {
                var definition = iface.GetGenericTypeDefinition();
                if (definition == typeof(ICommandHandler<,>) || definition == typeof(IQueryHandler<,>))
                {
                    services.AddScoped(iface, type);
                }
                else if (definition == typeof(ICommandHandler<>))
                {
                    var command = iface.GetGenericArguments()[0];
                    services.AddScoped(iface, type);
                    services.AddScoped(
                        typeof(ICommandHandler<,>).MakeGenericType(command, typeof(Unit)),
                        typeof(UnitCommandHandlerAdapter<>).MakeGenericType(command));
                }
                else if (definition == typeof(IIntegrationEventHandler<>))
                {
                    registry.Register(iface.GetGenericArguments()[0]);
                    services.AddScoped(iface, type);
                }
            }
        }

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped, includeInternalTypes: true);
        return services;
    }

    public static IServiceCollection AddScheduledJob<TJob>(this IServiceCollection services)
        where TJob : class, IScheduledJob
    {
        services.AddScoped<IScheduledJob, TJob>();
        return services;
    }

    /// <summary>Hosted services of the worker: outbox dispatch loop and the scheduled-job runner.</summary>
    public static IServiceCollection AddOpenPosBackgroundServices(this IServiceCollection services)
    {
        services.AddHostedService<OutboxDispatcherService>();
        services.AddHostedService<ScheduledJobRunner>();
        return services;
    }

    private static IntegrationEventTypeRegistry GetRegistry(IServiceCollection services)
    {
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(IntegrationEventTypeRegistry))?.ImplementationInstance as IntegrationEventTypeRegistry;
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
