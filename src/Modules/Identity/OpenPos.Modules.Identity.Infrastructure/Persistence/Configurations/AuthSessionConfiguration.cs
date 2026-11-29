// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="AuthSession" /> to the table <c>identity.auth_sessions</c>.</summary>
internal sealed class AuthSessionConfiguration : IEntityTypeConfiguration<AuthSession>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuthSession> builder)
    {
        builder.ToTable("auth_sessions");
        builder.HasKey(authSession => authSession.Id);
        builder.Property(authSession => authSession.RefreshHash).IsRequired().HasMaxLength(64);
        builder.Property(authSession => authSession.Ip).HasMaxLength(64);
        builder.Property(authSession => authSession.UserAgent).HasMaxLength(300);
        builder.HasIndex(authSession => authSession.RefreshHash).IsUnique();
        builder.HasIndex(authSession => authSession.FamilyId);
        builder.HasIndex(authSession => authSession.UserId);
        builder.HasIndex(authSession => authSession.TerminalId).HasFilter("terminal_id IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(authSession => authSession.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
