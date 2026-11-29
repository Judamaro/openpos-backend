// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="TerminalPairingCode"/> to its table.</summary>
internal sealed class TerminalPairingCodeConfiguration : IEntityTypeConfiguration<TerminalPairingCode>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TerminalPairingCode> builder)
    {
        builder.ToTable("terminal_pairing_codes");
        builder.HasKey(code => code.CodeHash);
        builder.Property(code => code.CodeHash).HasMaxLength(64);
        builder.HasIndex(code => code.ExpiresAt);
        builder.HasOne<Register>().WithMany().HasForeignKey(code => code.RegisterId).OnDelete(DeleteBehavior.Cascade);
    }
}
