// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps the option axes of a product to the <c>catalog</c> schema.</summary>
internal sealed class ProductOptionConfiguration : IEntityTypeConfiguration<ProductOption>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProductOption> builder)
    {
        builder.ToTable("product_options");
        builder.HasKey(option => option.Id);
        builder.Property(option => option.Id).ValueGeneratedNever(); // client-generated ids: an option or value added to a tracked graph must be inserted, not updated
        builder.Property(option => option.Name).IsRequired().HasMaxLength(30);
        builder.HasIndex(option => new { option.ProductId, option.Position }).IsUnique();
        builder.HasOne<Product>().WithMany().HasForeignKey(option => option.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(option => option.Values).WithOne().HasForeignKey(value => value.OptionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(option => option.Values).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.ToTable(table => table.HasCheckConstraint("ck_product_options_position", "position BETWEEN 1 AND 3"));
    }
}

/// <summary>Maps the values of an option to the <c>catalog</c> schema.</summary>
internal sealed class ProductOptionValueConfiguration : IEntityTypeConfiguration<ProductOptionValue>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProductOptionValue> builder)
    {
        builder.ToTable("product_option_values");
        builder.HasKey(value => value.Id);
        builder.Property(value => value.Id).ValueGeneratedNever();
        builder.Property(value => value.Value).IsRequired().HasMaxLength(30);
        builder.HasIndex(value => value.OptionId);
    }
}

/// <summary>Maps the value of each option axis of a variant to the <c>catalog</c> schema.</summary>
internal sealed class VariantOptionValueConfiguration : IEntityTypeConfiguration<VariantOptionValue>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<VariantOptionValue> builder)
    {
        builder.ToTable("variant_option_values");
        builder.HasKey(item => new { item.VariantId, item.OptionId });
        builder.HasIndex(item => item.ValueId);
        builder.HasOne<ProductOption>().WithMany().HasForeignKey(item => item.OptionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductOptionValue>().WithMany().HasForeignKey(item => item.ValueId).OnDelete(DeleteBehavior.Restrict);
    }
}
