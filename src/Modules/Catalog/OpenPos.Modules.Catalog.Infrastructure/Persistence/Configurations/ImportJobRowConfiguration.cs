// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>import_job_rows</c>; the rows die with their job.</summary>
internal sealed class ImportJobRowConfiguration : IEntityTypeConfiguration<ImportJobRow>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ImportJobRow> builder)
    {
        builder.ToTable("import_job_rows", table =>
        {
            table.HasCheckConstraint("ck_import_job_rows_status", "status IN ('VALID','ERROR','WARNING')");
            table.HasCheckConstraint("ck_import_job_rows_action", "action IN ('CREATE','UPDATE','UNCHANGED','INVALID')");
        });
        builder.HasKey(row => new { row.JobId, row.Row });
        builder.Property(row => row.Status).IsRequired().HasMaxLength(10);
        builder.Property(row => row.Action).IsRequired().HasMaxLength(10);
        builder.Property(row => row.Sku).HasColumnType("text");
        builder.Property(row => row.Values).HasColumnType("jsonb");
        builder.Property(row => row.Issues).HasColumnType("jsonb");
        builder.HasOne<ImportJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Cascade);
    }
}
