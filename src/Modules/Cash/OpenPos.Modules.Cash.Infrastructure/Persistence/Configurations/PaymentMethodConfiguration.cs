// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class PaymentMethodConfiguration : IEntityTypeConfiguration<PaymentMethod>
{
    public void Configure(EntityTypeBuilder<PaymentMethod> b)
    {
        b.ToTable("payment_methods");
        b.HasKey(entity => entity.Id);
        b.Ignore(entity => entity.DomainEvents);
        b.Ignore(entity => entity.IsActive);
        b.Property(entity => entity.Code).IsRequired().HasMaxLength(40);
        b.Property(entity => entity.Name).IsRequired().HasMaxLength(80);
        b.Property(entity => entity.Kind).HasUpperSnakeConversion(20);
        b.Property(entity => entity.PluginProvider).HasMaxLength(60);
        b.Property(entity => entity.Status).HasUpperSnakeConversion(20);
        b.Property(entity => entity.BranchIds).HasColumnType("uuid[]");
        b.HasIndex(entity => entity.Code).IsUnique();
    }
}
