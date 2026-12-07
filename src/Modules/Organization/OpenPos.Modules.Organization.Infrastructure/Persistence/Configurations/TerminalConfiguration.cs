// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Terminal"/> to its table.</summary>
internal sealed class TerminalConfiguration : IEntityTypeConfiguration<Terminal>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Terminal> builder)
    {
        builder.ToTable("terminals");
        builder.HasKey(terminal => terminal.Id);
        builder.Ignore(terminal => terminal.DomainEvents);
        builder.Ignore(terminal => terminal.IsActive);
        builder.Property(terminal => terminal.Name).IsRequired().HasMaxLength(100);
        builder.Property(terminal => terminal.DeviceTokenHash).IsRequired().HasMaxLength(64);
        builder.Property(terminal => terminal.Platform).IsRequired().HasMaxLength(50);
        builder.Property(terminal => terminal.AppVersion).HasMaxLength(50);
        builder.Property(terminal => terminal.PendingOperations).HasDefaultValue(0);
        builder.Property(terminal => terminal.Status).HasUpperSnakeConversion(20);
        builder.HasIndex(terminal => terminal.DeviceTokenHash).IsUnique();
        builder.HasOne<Register>().WithMany().HasForeignKey(terminal => terminal.RegisterId).OnDelete(DeleteBehavior.Restrict);
    }
}
