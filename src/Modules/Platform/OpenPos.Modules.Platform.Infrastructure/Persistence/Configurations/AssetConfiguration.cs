// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Asset" /> to <c>platform.assets</c>.</summary>
internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("assets");
        builder.HasKey(asset => asset.Id);
        builder.Property(asset => asset.ContentType).IsRequired().HasMaxLength(100);
        builder.Property(asset => asset.Sha256).IsRequired().HasMaxLength(64);
        builder.Property(asset => asset.Path).IsRequired().HasMaxLength(300);
    }
}
