// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.SharedKernel;
using OpenPos.Web.Modules;
using OpenPos.Web.Security;

namespace OpenPos.ArchitectureTests;

/// <summary>Rules over the real endpoint table of the API host (CFG-02: every endpoint declares who may call it).</summary>
public sealed class EndpointRulesTests : IClassFixture<EndpointRulesTests.ApiFactory>
{
    private readonly ApiFactory _factory;

    public EndpointRulesTests(ApiFactory factory) => _factory = factory;

    private List<RouteEndpoint> Endpoints() =>
        _factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().ToList();

    [Fact]
    public void Every_mapped_endpoint_declares_a_permission_authentication_or_public_access()
    {
        var endpoints = Endpoints();
        endpoints.Count.ShouldBeGreaterThan(3);

        var withoutPolicy = endpoints.Where(e => !e.Metadata.HasAccessPolicy()).Select(e => $"{e.DisplayName} ({e.RoutePattern.RawText})").ToList();

        withoutPolicy.ShouldBeEmpty($"Endpoints without RequirePermission / RequireAuthenticatedUser / AllowAnonymousPublic: {string.Join("; ", withoutPolicy)}");
    }

    [Fact]
    public void Infrastructure_endpoints_are_present_and_public()
    {
        var patterns = Endpoints().Select(e => e.RoutePattern.RawText).ToList();
        patterns.ShouldContain("/health/live");
        patterns.ShouldContain("/health/ready");
        patterns.ShouldContain("/api/v1/openapi.json");
        patterns.ShouldContain(p => p != null && p.StartsWith("/docs", StringComparison.Ordinal));
    }

    [Fact]
    public void Required_permissions_exist_in_the_Annex_A_catalog()
    {
        var unknown = Endpoints()
            .Select(e => e.Metadata.GetMetadata<PermissionRequirementMetadata>()?.Permission)
            .Where(p => p is not null && !PermissionCodes.All.Contains(p))
            .Distinct()
            .ToList();

        unknown.ShouldBeEmpty($"Unknown permission codes: {string.Join(", ", unknown)}");
    }

    [Fact]
    public void Every_sensitive_permission_guarding_an_endpoint_appears_in_an_audited_action()
    {
        var audited = Architecture.Modules
            .SelectMany(m => Architecture.SafeTypes(m.Assembly))
            .SelectMany(t => t.GetCustomAttributes(typeof(AuditedAttribute), inherit: false).Cast<AuditedAttribute>())
            .Select(a => a.Permission)
            .ToHashSet();

        audited.Where(p => !PermissionCodes.All.Contains(p)).ShouldBeEmpty("[Audited] must name a permission of Annex A");

        var guardedSensitive = Endpoints()
            .Select(e => e.Metadata.GetMetadata<PermissionRequirementMetadata>()?.Permission)
            .Where(p => p is not null && PermissionCodes.IsSensitive(p))
            .Distinct()
            .ToList();

        guardedSensitive.Where(p => !audited.Contains(p!)).ShouldBeEmpty("Sensitive permissions need an [Audited(\"perm\")] command or IAuditableCommand");
    }

    [Fact]
    public void Every_module_registers_its_migrator_in_the_api_host()
    {
        var registered = _factory.Services.GetServices<IModuleMigrator>().Select(m => m.Module).ToHashSet();

        // Contracts-only modules (a port published before its module exists) have no installer yet.
        foreach (var module in Architecture.ModuleNames.Where(n => Architecture.Modules.Any(m => m.Module == n && m.Layer == Layer.Infrastructure)))
        {
            registered.ShouldContain(module, $"module {module} must register an IModuleMigrator (RegisterMigrators)");
        }

        _factory.Services.GetServices<IModuleInstaller>().ShouldBeEmpty(); // production hosts keep installers out of DI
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
