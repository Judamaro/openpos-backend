// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>PAG-05: no type, DTO, entity or column may be able to carry card data. Also code conventions of plan §5.</summary>
public sealed class ConventionTests
{
    private static readonly HashSet<string> ForbiddenNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "pan", "cardnumber", "cvv", "cvc", "expirydate", "track",
    };

    private static string Normalize(string name) => name.Replace("_", string.Empty, StringComparison.Ordinal);

    private static bool IsForbidden(string name) => ForbiddenNames.Contains(Normalize(name));

    [Fact]
    public void Types_Always_HaveNoMembersNamedAfterCardData()
    {
        var offenders = new List<string>();
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        foreach (var type in Architecture.AllOpenPosAssemblies.SelectMany(Architecture.SafeTypes))
        {
            offenders.AddRange(type.GetProperties(all).Where(property => IsForbidden(property.Name)).Select(property => $"{type.FullName}.{property.Name}"));
            offenders.AddRange(type.GetFields(all).Where(field => IsForbidden(field.Name)).Select(field => $"{type.FullName}.{field.Name}"));
            foreach (var constructor in type.GetConstructors(all))
            {
                offenders.AddRange(constructor.GetParameters().Where(parameter => parameter.Name is not null && IsForbidden(parameter.Name)).Select(parameter => $"{type.FullName}.ctor({parameter.Name})"));
            }

            foreach (var method in type.GetMethods(all).Where(method => !method.IsSpecialName))
            {
                offenders.AddRange(method.GetParameters().Where(parameter => parameter.Name is not null && IsForbidden(parameter.Name)).Select(parameter => $"{type.FullName}.{method.Name}({parameter.Name})"));
            }
        }

        Assert.True(!offenders.Any(), $"Card data names found (PAG-05): {string.Join(", ", offenders)}");
    }

    [Fact]
    public void DatabaseModel_Always_HasNoTableOrColumnNamedAfterCardData()
    {
        var offenders = new List<string>();
        foreach (var infrastructure in Architecture.Modules.Where(moduleAssembly => moduleAssembly.Layer == Layer.Infrastructure))
        {
            foreach (var contextType in Architecture.SafeTypes(infrastructure.Assembly).Where(type => !type.IsAbstract && typeof(ModuleDbContext).IsAssignableFrom(type)))
            {
                var builder = (DbContextOptionsBuilder)Activator.CreateInstance(typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType))!;
                ModuleDbContextOptions.Configure(builder, "arch", "Host=localhost;Database=arch");
                using var context = (DbContext)Activator.CreateInstance(contextType, builder.Options, null)!;

                foreach (var entity in context.Model.GetEntityTypes())
                {
                    if (entity.GetTableName() is { } table && IsForbidden(table))
                    {
                        offenders.Add($"{contextType.Name}: table {table}");
                    }

                    offenders.AddRange(entity.GetProperties()
                        .Select(property => property.GetColumnName())
                        .Where(IsForbidden)
                        .Select(columnName => $"{contextType.Name}: {entity.GetTableName()}.{columnName}"));
                }
            }
        }

        Assert.True(!offenders.Any(), $"Card data columns found (PAG-05): {string.Join(", ", offenders)}");
    }

    [Fact]
    public void HandlersValidatorsAndInstallers_Always_AreSealed()
    {
        var offenders = new List<string>();
        foreach (var type in Architecture.Modules.SelectMany(moduleAssembly => Architecture.SafeTypes(moduleAssembly.Assembly)).Where(type => type is { IsClass: true, IsAbstract: false }))
        {
            var implementsKnown = type.GetInterfaces().Any(interfaceType =>
                interfaceType.FullName == "OpenPos.Web.Modules.IModuleInstaller"
                || (interfaceType.IsGenericType && interfaceType.GetGenericTypeDefinition().FullName is { } name
                    && (name.StartsWith("OpenPos.Application.Abstractions.Messaging.ICommandHandler", StringComparison.Ordinal)
                        || name.StartsWith("OpenPos.Application.Abstractions.Messaging.IQueryHandler", StringComparison.Ordinal)
                        || name.StartsWith("OpenPos.Application.Abstractions.Events.IIntegrationEventHandler", StringComparison.Ordinal)
                        || name.StartsWith("FluentValidation.IValidator", StringComparison.Ordinal))));
            if (implementsKnown && !type.IsSealed)
            {
                offenders.Add(type.FullName!);
            }
        }

        Assert.True(!offenders.Any(), $"These types must be sealed: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void ErrorCodes_Always_HaveSpanishAndEnglishTitle()
    {
        var web = Architecture.BuildingBlocks.Single(assembly => assembly.GetName().Name == Architecture.WebBlock);
        var titles = new OpenPos.Web.Problems.ErrorTitleProvider();

        foreach (var code in OpenPos.SharedKernel.ErrorCodes.All.Keys)
        {
            Assert.True(code != (titles.GetTitle(code, "es")), $"missing Spanish title for {code}");
            Assert.True(code != (titles.GetTitle(code, "en")), $"missing English title for {code}");
            Assert.True((titles.GetTitle(code, "en")) != (titles.GetTitle(code, "es")), $"{code} has the same title in both languages");
        }

        Assert.NotNull(web);
    }

    [Fact]
    public void IntegrationEventPayloads_Always_LiveInContractsAssemblies()
    {
        // D-10: other modules subscribe to events, so the payload types must be visible through the publisher's Contracts project.
        var offenders = Architecture.AllOpenPosAssemblies
            .Where(assembly => !assembly.GetName().Name!.EndsWith(".Contracts", StringComparison.Ordinal))
            .SelectMany(Architecture.SafeTypes)
            .Where(type => type.GetCustomAttributes(typeof(OpenPos.SharedKernel.Events.IntegrationEventTypeAttribute), inherit: false).Length > 0)
            .Select(type => type.FullName!)
            .ToList();

        Assert.True(!offenders.Any(), $"Types with [IntegrationEventType] must be declared in a *.Contracts assembly: {string.Join(", ", offenders)}");
    }
}
