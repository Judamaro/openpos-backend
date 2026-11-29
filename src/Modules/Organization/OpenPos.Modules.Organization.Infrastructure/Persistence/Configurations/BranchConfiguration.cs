// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Branch"/> to its table.</summary>
internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("branches");
        builder.HasKey(branch => branch.Id);
        builder.Ignore(branch => branch.DomainEvents);
        builder.Property(branch => branch.Code).IsRequired().HasMaxLength(30);
        builder.Property(branch => branch.Name).IsRequired().HasMaxLength(200);
        builder.Property(branch => branch.Address).HasMaxLength(300);
        builder.Property(branch => branch.Phone).HasMaxLength(40);
        builder.Property(branch => branch.Timezone).HasMaxLength(64);
        builder.Property(branch => branch.FiscalEstablishmentCode).HasMaxLength(30);
        builder.Property(branch => branch.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(branch => branch.Code).IsUnique();
        builder.HasIndex(branch => branch.IsMain).IsUnique().HasFilter("is_main");
    }
}
