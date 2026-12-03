// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="StockCount"/> to its table.</summary>
internal sealed class StockCountConfiguration : IEntityTypeConfiguration<StockCount>
{
    /// <summary>Name of the partial unique index that allows one OPEN or SUBMITTED count per branch (INV-04 RN-2).</summary>
    public const string InProgressIndex = "ix_stock_counts_branch_in_progress";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StockCount> builder)
    {
        builder.ToTable("stock_counts");
        builder.HasKey(count => count.Id);
        builder.Ignore(count => count.DomainEvents);
        builder.Property(count => count.Scope).HasUpperSnakeConversion(20);
        builder.Property(count => count.Status).HasUpperSnakeConversion(20);
        builder.Property(count => count.Uncounted)
            .HasColumnName("uncounted_policy")
            .HasMaxLength(20)
            .HasConversion(policy => policy == null ? null : policy.ToString()!.ToUpperInvariant(), text => text == null ? null : Enum.Parse<UncountedPolicy>(text, true));
        builder.Property(count => count.Note).HasMaxLength(500);
        builder.HasIndex(count => new { count.BranchId, count.Number }).IsUnique();
        builder.HasIndex(count => count.BranchId).IsUnique().HasDatabaseName(InProgressIndex).HasFilter("status IN ('OPEN', 'SUBMITTED')");
        builder.HasMany(count => count.Lines).WithOne().HasForeignKey(line => line.CountId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(count => count.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
