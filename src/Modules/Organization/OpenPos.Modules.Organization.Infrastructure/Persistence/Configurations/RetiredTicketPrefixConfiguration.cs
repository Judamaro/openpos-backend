// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="RetiredTicketPrefix"/> to its table.</summary>
internal sealed class RetiredTicketPrefixConfiguration : IEntityTypeConfiguration<RetiredTicketPrefix>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RetiredTicketPrefix> builder)
    {
        builder.ToTable("retired_ticket_prefixes");
        builder.HasKey(retired => retired.Id);
        builder.Ignore(retired => retired.DomainEvents);
        builder.Property(retired => retired.Prefix).IsRequired().HasMaxLength(10);
        builder.HasIndex(retired => retired.Prefix).IsUnique();
        builder.HasOne<Register>().WithMany().HasForeignKey(retired => retired.RegisterId).OnDelete(DeleteBehavior.Restrict);
    }
}
