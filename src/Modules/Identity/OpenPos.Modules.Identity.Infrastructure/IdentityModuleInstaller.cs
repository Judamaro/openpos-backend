// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure;
using OpenPos.Modules.Identity.Application;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Application.Auth;
using OpenPos.Modules.Identity.Application.Provisioning;
using OpenPos.Modules.Identity.Application.Services;
using OpenPos.Modules.Identity.Application.Users;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.Modules.Identity.Infrastructure.Endpoints;
using OpenPos.Modules.Identity.Infrastructure.Persistence;
using OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;
using OpenPos.Modules.Identity.Infrastructure.Seed;
using OpenPos.Modules.Identity.Infrastructure.Services;
using OpenPos.Web.Modules;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Identity.Infrastructure;

/// <summary>Installer of the Identity module (schema <c>identity</c>): users, roles, authentication, overrides, API keys.</summary>
public sealed class IdentityModuleInstaller : IModuleInstaller
{
    public string Name => "Identity";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IdentityDbContext>(IdentityDbContext.SchemaName);
        services.AddHandlersFromAssembly(typeof(LoginCommand).Assembly);

        services.AddScoped<IIdentityUnitOfWork, IdentityUnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAdminGuard, AdminGuard>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IAuthSessionRepository, AuthSessionRepository>();
        services.AddScoped<IAttemptStore, AttemptStore>();
        services.AddScoped<IOverrideTokenRepository, OverrideTokenRepository>();
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
        services.AddScoped<ISecuritySettingsRepository, SecuritySettingsRepository>();
        services.AddScoped<IIdentityReadModel, IdentityReadModel>();
        services.AddSingleton<ICompromisedPasswordList, CompromisedPasswordList>();

        // Application services.
        services.AddScoped<PasswordPolicyService>();
        services.AddScoped<PinService>();
        services.AddScoped<SessionService>();
        services.AddScoped<AuthRecorder>();
        services.AddScoped<AssignmentResolver>();
        services.AddScoped<UserAdministrationRecorder>();

        // Permissions are resolved from the database, cached by (user, branch, perm_version).
        services.AddSingleton<PermissionCache>();
        services.AddScoped<PermissionResolver>();
        services.AddScoped<IPermissionResolver>(sp => sp.GetRequiredService<PermissionResolver>());
        services.AddScoped<IActorAuthorizationResolver>(sp => sp.GetRequiredService<PermissionResolver>());
        services.AddScoped<IOverrideTokenConsumer, OverrideTokenConsumer>();

        // Public contracts.
        services.AddScoped<IIdentityProvisioning, IdentityProvisioningService>();
        services.AddScoped<ISessionRevocation, SessionRevocation>();
        services.AddScoped<IUserDirectory, UserDirectory>();

        services.AddSingleton<IExceptionMapper, UniqueViolationExceptionMapper>();

        // API keys: `Authorization: Bearer pos_sk_...` (the API host adds the policy scheme that selects this handler).
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(OpenPosAuthSchemes.ApiKey, _ => { });
    }

    public void RegisterMigrators(IServiceCollection services) =>
        services.AddSingleton<IModuleMigrator>(new IdentityModuleMigrator());

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAuthEndpoints();
        endpoints.MapUserEndpoints();
        endpoints.MapSecurityAndApiKeyEndpoints();
    }
}
