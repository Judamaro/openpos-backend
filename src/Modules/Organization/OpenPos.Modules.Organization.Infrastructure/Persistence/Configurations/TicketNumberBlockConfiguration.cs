// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="TicketNumberBlock"/> to its table.</summary>
internal sealed class TicketNumberBlockConfiguration : IEntityTypeConfiguration<TicketNumberBlock>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TicketNumberBlock> builder)
    {
        builder.ToTable("ticket_number_blocks", table => table.HasCheckConstraint("ck_ticket_number_blocks_range", "range_from >= 1 AND range_to >= range_from"));
        builder.HasKey(block => block.Id);
        builder.Ignore(block => block.DomainEvents);
        builder.Property(block => block.Prefix).IsRequired().HasMaxLength(10);
        builder.PrimitiveCollection(block => block.UsedNumbers).HasColumnType("bigint[]");
        builder.HasIndex(block => new { block.RegisterId, block.RangeFrom }).IsUnique();
        builder.HasIndex(block => block.TerminalId);
        builder.HasOne<Register>().WithMany().HasForeignKey(block => block.RegisterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(block => block.TerminalId).OnDelete(DeleteBehavior.Restrict);
    }
}
