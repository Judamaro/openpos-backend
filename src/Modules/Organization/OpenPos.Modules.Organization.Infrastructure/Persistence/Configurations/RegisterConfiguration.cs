// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Register"/> to its table.</summary>
internal sealed class RegisterConfiguration : IEntityTypeConfiguration<Register>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Register> builder)
    {
        builder.ToTable("registers", table => table.HasCheckConstraint("ck_registers_next_ticket_number", "next_ticket_number >= 1"));
        builder.HasKey(register => register.Id);
        builder.Ignore(register => register.DomainEvents);
        builder.Property(register => register.Code).IsRequired().HasMaxLength(30);
        builder.Property(register => register.Name).IsRequired().HasMaxLength(100);
        builder.Property(register => register.TicketPrefix).IsRequired().HasMaxLength(10);
        builder.Property(register => register.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(register => new { register.BranchId, register.Code }).IsUnique();
        builder.HasIndex(register => register.TicketPrefix).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(register => register.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
