// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps import jobs to the <c>catalog</c> schema.</summary>
internal sealed class ImportJobConfiguration : IEntityTypeConfiguration<ImportJob>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ImportJob> builder)
    {
        builder.ToTable("import_jobs");
        builder.HasKey(job => job.Id);
        builder.Ignore(job => job.DomainEvents);
        builder.Property(job => job.Type).IsRequired().HasMaxLength(20);
        builder.Property(job => job.Mode).HasUpperSnakeConversion(20);
        builder.Property(job => job.Status).HasUpperSnakeConversion(20);
        builder.Property(job => job.FailureReason).HasMaxLength(500);
        builder.Property<DateTimeOffset?>("ClaimedAt");
        builder.OwnsOne(job => job.Options, options => options.ToJson("options"));
        builder.HasIndex(job => job.Status);
    }
}
