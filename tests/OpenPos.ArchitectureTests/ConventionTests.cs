// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using OpenPos.Infrastructure.Persistence;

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
    public void No_type_has_members_named_after_card_data()
    {
        var offenders = new List<string>();
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        foreach (var type in Architecture.AllOpenPosAssemblies.SelectMany(Architecture.SafeTypes))
        {
            offenders.AddRange(type.GetProperties(all).Where(p => IsForbidden(p.Name)).Select(p => $"{type.FullName}.{p.Name}"));
            offenders.AddRange(type.GetFields(all).Where(f => IsForbidden(f.Name)).Select(f => $"{type.FullName}.{f.Name}"));
            foreach (var constructor in type.GetConstructors(all))
            {
                offenders.AddRange(constructor.GetParameters().Where(p => p.Name is not null && IsForbidden(p.Name)).Select(p => $"{type.FullName}.ctor({p.Name})"));
            }

            foreach (var method in type.GetMethods(all).Where(m => !m.IsSpecialName))
            {
                offenders.AddRange(method.GetParameters().Where(p => p.Name is not null && IsForbidden(p.Name)).Select(p => $"{type.FullName}.{method.Name}({p.Name})"));
            }
        }

        offenders.ShouldBeEmpty($"Card data names found (PAG-05): {string.Join(", ", offenders)}");
    }

    [Fact]
    public void No_database_table_or_column_is_named_after_card_data()
    {
        var offenders = new List<string>();
        foreach (var infrastructure in Architecture.Modules.Where(m => m.Layer == Layer.Infrastructure))
        {
            foreach (var contextType in Architecture.SafeTypes(infrastructure.Assembly).Where(t => !t.IsAbstract && typeof(ModuleDbContext).IsAssignableFrom(t)))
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
                        .Select(p => p.GetColumnName())
                        .Where(IsForbidden)
                        .Select(c => $"{contextType.Name}: {entity.GetTableName()}.{c}"));
                }
            }
        }

        offenders.ShouldBeEmpty($"Card data columns found (PAG-05): {string.Join(", ", offenders)}");
    }

    [Fact]
    public void Handlers_validators_and_installers_are_sealed()
    {
        var offenders = new List<string>();
        foreach (var type in Architecture.Modules.SelectMany(m => Architecture.SafeTypes(m.Assembly)).Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            var implementsKnown = type.GetInterfaces().Any(i =>
                i.FullName == "OpenPos.Web.Modules.IModuleInstaller"
                || (i.IsGenericType && i.GetGenericTypeDefinition().FullName is { } name
                    && (name.StartsWith("OpenPos.Application.Abstractions.Messaging.ICommandHandler", StringComparison.Ordinal)
                        || name.StartsWith("OpenPos.Application.Abstractions.Messaging.IQueryHandler", StringComparison.Ordinal)
                        || name.StartsWith("OpenPos.Application.Abstractions.Events.IIntegrationEventHandler", StringComparison.Ordinal)
                        || name.StartsWith("FluentValidation.IValidator", StringComparison.Ordinal))));
            if (implementsKnown && !type.IsSealed)
            {
                offenders.Add(type.FullName!);
            }
        }

        offenders.ShouldBeEmpty($"These types must be sealed: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void Every_error_code_has_a_Spanish_and_an_English_title()
    {
        var web = Architecture.BuildingBlocks.Single(a => a.GetName().Name == Architecture.WebBlock);
        var titles = new OpenPos.Web.Problems.ErrorTitleProvider();

        foreach (var code in OpenPos.SharedKernel.ErrorCodes.All.Keys)
        {
            titles.GetTitle(code, "es").ShouldNotBe(code, $"missing Spanish title for {code}");
            titles.GetTitle(code, "en").ShouldNotBe(code, $"missing English title for {code}");
            titles.GetTitle(code, "es").ShouldNotBe(titles.GetTitle(code, "en"), $"{code} has the same title in both languages");
        }

        web.ShouldNotBeNull();
    }

    [Fact]
    public void Integration_event_payloads_live_in_Contracts_assemblies()
    {
        // D-10: other modules subscribe to events, so the payload types must be visible through the publisher's Contracts project.
        var offenders = Architecture.AllOpenPosAssemblies
            .Where(a => !a.GetName().Name!.EndsWith(".Contracts", StringComparison.Ordinal))
            .SelectMany(Architecture.SafeTypes)
            .Where(t => t.GetCustomAttributes(typeof(OpenPos.SharedKernel.Events.IntegrationEventTypeAttribute), inherit: false).Length > 0)
            .Select(t => t.FullName!)
            .ToList();

        offenders.ShouldBeEmpty($"Types with [IntegrationEventType] must be declared in a *.Contracts assembly: {string.Join(", ", offenders)}");
    }
}
