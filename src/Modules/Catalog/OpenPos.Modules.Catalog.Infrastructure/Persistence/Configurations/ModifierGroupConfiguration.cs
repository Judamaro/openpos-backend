// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps the modifier groups to the <c>catalog</c> schema.</summary>
internal sealed class ModifierGroupConfiguration : IEntityTypeConfiguration<ModifierGroup>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ModifierGroup> builder)
    {
        builder.ToTable("modifier_groups");
        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).ValueGeneratedNever();
        builder.Ignore(group => group.DomainEvents);
        builder.Property(group => group.Name).IsRequired().HasMaxLength(60);
        builder.Property(group => group.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(group => group.Status);
        builder.HasMany(group => group.Options).WithOne().HasForeignKey(option => option.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(group => group.Options).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.ToTable(table => table.HasCheckConstraint("ck_modifier_groups_select", "min_select >= 0 AND max_select >= 1 AND max_select >= min_select"));
    }
}

/// <summary>Maps the options of the modifier groups to the <c>catalog</c> schema.</summary>
internal sealed class ModifierOptionConfiguration : IEntityTypeConfiguration<ModifierOption>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ModifierOption> builder)
    {
        builder.ToTable("modifier_options");
        builder.HasKey(option => option.Id);
        builder.Property(option => option.Id).ValueGeneratedNever(); // client-generated ids: an option added to a tracked group must be inserted, not updated
        builder.Property(option => option.Name).IsRequired().HasMaxLength(60);
        builder.Property(option => option.PriceDelta).HasColumnType("numeric(19,4)");
        builder.Property(option => option.ConsumesQuantity).HasColumnType("numeric(19,3)");
        builder.Property(option => option.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(option => option.GroupId);
        builder.HasIndex(option => option.ConsumesVariantId);
        builder.HasOne<ProductVariant>().WithMany().HasForeignKey(option => option.ConsumesVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("ck_modifier_options_price", "price_delta >= 0");
            table.HasCheckConstraint("ck_modifier_options_consumption", "(consumes_variant_id IS NULL AND consumes_quantity IS NULL) OR (consumes_variant_id IS NOT NULL AND consumes_quantity > 0)");
        });
    }
}

/// <summary>Maps the assignment of modifier groups to products to the <c>catalog</c> schema.</summary>
internal sealed class ProductModifierGroupConfiguration : IEntityTypeConfiguration<ProductModifierGroup>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProductModifierGroup> builder)
    {
        builder.ToTable("product_modifier_groups");
        builder.HasKey(item => new { item.ProductId, item.GroupId });
        builder.HasIndex(item => item.GroupId);
        builder.HasOne<Product>().WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ModifierGroup>().WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
    }
}
