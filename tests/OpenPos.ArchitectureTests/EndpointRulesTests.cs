// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>Rules over the real endpoint table of the API host (CFG-02: every endpoint declares who may call it).</summary>
public sealed class EndpointRulesTests : IClassFixture<EndpointRulesTests.ApiFactory>
{
    private readonly ApiFactory _factory;

    public EndpointRulesTests(ApiFactory factory) => _factory = factory;

    private List<RouteEndpoint> Endpoints() =>
        _factory.Services.GetServices<EndpointDataSource>().SelectMany(dataSource => dataSource.Endpoints).OfType<RouteEndpoint>().ToList();

    [Fact]
    public void MappedEndpoints_Always_DeclarePermissionAuthenticationOrPublicAccess()
    {
        var endpoints = Endpoints();
        Assert.True(endpoints.Count > 3);

        var withoutPolicy = endpoints.Where(endpoint => !endpoint.Metadata.HasAccessPolicy()).Select(endpoint => $"{endpoint.DisplayName} ({endpoint.RoutePattern.RawText})").ToList();

        Assert.True(!withoutPolicy.Any(), $"Endpoints without RequirePermission / RequireAuthenticatedUser / AllowAnonymousPublic: {string.Join("; ", withoutPolicy)}");
    }

    [Fact]
    public void InfrastructureEndpoints_WhenMapped_ArePresentAndPublic()
    {
        var patterns = Endpoints().Select(endpoint => endpoint.RoutePattern.RawText).ToList();
        Assert.Contains("/health/live", patterns);
        Assert.Contains("/health/ready", patterns);
        Assert.Contains("/api/v1/openapi.json", patterns);
        Assert.Contains(patterns, permission => permission != null && permission.StartsWith("/docs", StringComparison.Ordinal));
    }

    [Fact]
    public void RequiredPermissions_Always_ExistInAnnexACatalog()
    {
        var unknown = Endpoints()
            .Select(endpoint => endpoint.Metadata.GetMetadata<PermissionRequirementMetadata>()?.Permission)
            .Where(permission => permission is not null && !PermissionCodes.All.Contains(permission))
            .Distinct()
            .ToList();

        Assert.True(!unknown.Any(), $"Unknown permission codes: {string.Join(", ", unknown)}");
    }

    [Fact]
    public void SensitivePermissions_GuardingEndpoints_AppearInAuditedAction()
    {
        var audited = Architecture.Modules
            .SelectMany(moduleAssembly => Architecture.SafeTypes(moduleAssembly.Assembly))
            .SelectMany(type => type.GetCustomAttributes(typeof(AuditedAttribute), inherit: false).Cast<AuditedAttribute>())
            .Select(attribute => attribute.Permission)
            .ToHashSet();

        Assert.True(!(audited.Where(permission => !PermissionCodes.All.Contains(permission))).Any(), "[Audited] must name a permission of Annex A");

        var guardedSensitive = Endpoints()
            .Select(endpoint => endpoint.Metadata.GetMetadata<PermissionRequirementMetadata>()?.Permission)
            .Where(permission => permission is not null && PermissionCodes.IsSensitive(permission))
            .Distinct()
            .ToList();

        Assert.True(!(guardedSensitive.Where(permission => !audited.Contains(permission!))).Any(), "Sensitive permissions need an [Audited(\"perm\")] command or IAuditableCommand");
    }

    [Fact]
    public void Modules_InApiHost_RegisterTheirMigrator()
    {
        var registered = _factory.Services.GetServices<IModuleMigrator>().Select(moduleAssembly => moduleAssembly.Module).ToHashSet();

        // Contracts-only modules (a port published before its module exists) have no installer yet.
        foreach (var module in Architecture.ModuleNames.Where(name => Architecture.Modules.Any(moduleAssembly => moduleAssembly.Module == name && moduleAssembly.Layer == Layer.Infrastructure)))
        {
            Assert.True(registered.Contains(module), $"module {module} must register an IModuleMigrator (RegisterMigrators)");
        }

        Assert.Empty(_factory.Services.GetServices<IModuleInstaller>()); // production hosts keep installers out of DI
    }

    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // No database needed: endpoint enumeration never touches it.
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", "Host=localhost;Port=1;Database=arch;Username=x;Password=x");
            builder.UseSetting("Jwt:SigningKey", "architecture-tests-signing-key-0123456789abcdef");
            builder.UseSetting("Database:MigrateOnStartup", "false");
            builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        }
    }
}
