// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps categories to the <c>catalog</c> schema.</summary>
internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories");
        builder.HasKey(category => category.Id);
        builder.Ignore(category => category.DomainEvents);
        builder.Property(category => category.Name).IsRequired().HasMaxLength(100);
        builder.Property(category => category.CodePrefix).IsRequired().HasMaxLength(8);
        builder.Property(category => category.Color).HasMaxLength(20);
        builder.Property(category => category.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(category => category.ParentId);
        builder.HasOne<Category>().WithMany().HasForeignKey(category => category.ParentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaxProfile>().WithMany().HasForeignKey(category => category.TaxProfileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasQueryFilter(category => category.DeletedAt == null);
    }
}
