// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence.Configurations;

internal sealed class SyncIdAliasConfiguration : IEntityTypeConfiguration<SyncIdAlias>
{
    public void Configure(EntityTypeBuilder<SyncIdAlias> builder)
    {
        builder.ToTable("sync_id_aliases");
        builder.HasKey(alias => new { alias.EntityType, alias.ClientId });
        builder.Property(alias => alias.EntityType).HasMaxLength(40).IsRequired();
    }
}
