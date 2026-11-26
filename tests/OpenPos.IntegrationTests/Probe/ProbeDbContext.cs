// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Infrastructure.Persistence;
using OpenPos.SharedKernel.Domain;

namespace OpenPos.IntegrationTests.Probe;

public sealed class Widget : AggregateRoot<Guid>
{
    private Widget()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public static Widget Create(string name) => new() { Id = Guid.CreateVersion7(), Name = name };

    public void Rename(string name) => Name = name;
}

/// <summary>A throwaway module context (schema <c>probe</c>) used to test the ModuleDbContext conventions.</summary>
public sealed class ProbeDbContext(DbContextOptions<ProbeDbContext> options, ModuleDbContextServices? services = null) : ModuleDbContext(options, services)
{
    public const string SchemaName = "probe";

    public DbSet<Widget> Widgets => Set<Widget>();

    protected override string Schema => SchemaName;

    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Widget>(b =>
        {
            b.ToTable("widgets");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).IsRequired();
            b.Ignore(x => x.DomainEvents);
        });
}
