// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>export_jobs</c>.</summary>
internal sealed class ExportJobConfiguration : IEntityTypeConfiguration<ExportJob>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ExportJob> builder)
    {
        builder.ToTable("export_jobs", table => table.HasCheckConstraint("ck_export_jobs_status", "status IN ('PENDING','PROCESSING','COMPLETED','FAILED','EXPIRED')"));
        builder.HasKey(job => job.Id);
        builder.Property(job => job.Id).ValueGeneratedNever();
        builder.Property(job => job.Report).IsRequired().HasMaxLength(60);
        builder.Property(job => job.Params).HasColumnType("jsonb");
        builder.Property(job => job.Format).IsRequired().HasMaxLength(10);
        builder.Property(job => job.Delimiter).IsRequired().HasMaxLength(2);
        builder.Property(job => job.PageSize).IsRequired().HasMaxLength(10);
        builder.Property(job => job.Status).HasUpperSnakeConversion(20);
        builder.Property(job => job.FileName).HasMaxLength(200);
        builder.Property(job => job.ContentType).HasMaxLength(100);
        builder.Property(job => job.Error).HasMaxLength(2000);
        builder.HasIndex(job => new { job.Status, job.CreatedAt });
        builder.HasIndex(job => job.ExpiresAt);
    }
}
