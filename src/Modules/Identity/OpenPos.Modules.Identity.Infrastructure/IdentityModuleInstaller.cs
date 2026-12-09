// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure;

/// <summary>Installer of the Identity module (schema <c>identity</c>): users, roles, authentication, overrides, API keys.</summary>
public sealed class IdentityModuleInstaller : IModuleInstaller
{
    /// <inheritdoc />
    public string Name => "Identity";

    /// <inheritdoc />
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
        services.AddScoped<IPermissionResolver>(provider => provider.GetRequiredService<PermissionResolver>());
        services.AddScoped<IActorAuthorizationResolver>(provider => provider.GetRequiredService<PermissionResolver>());
        services.AddScoped<IOverrideTokenConsumer, OverrideTokenConsumer>();

        // Public contracts.
        services.AddScoped<IIdentityProvisioning, IdentityProvisioningService>();
        services.AddScoped<IServiceAccountProvisioning, ServiceAccountProvisioningService>();
        services.AddScoped<ISessionRevocation, SessionRevocation>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<IPasswordConfirmation, PasswordConfirmation>();
        services.AddScoped<IBranchScopeResolver, BranchScopeResolver>();
        services.AddScoped<IOfflineUserDirectory, OfflineUserDirectory>();

        services.AddSingleton<IExceptionMapper, UniqueViolationExceptionMapper>();

        // API keys: `Authorization: Bearer pos_sk_...` (the API host adds the policy scheme that selects this handler).
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(OpenPosAuthSchemes.ApiKey, _ => { });
    }

    /// <inheritdoc />
    public void RegisterMigrators(IServiceCollection services) =>
        services.AddSingleton<IModuleMigrator>(new IdentityModuleMigrator());

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAuthEndpoints();
        endpoints.MapUserEndpoints();
        endpoints.MapSecurityAndApiKeyEndpoints();
    }
}
