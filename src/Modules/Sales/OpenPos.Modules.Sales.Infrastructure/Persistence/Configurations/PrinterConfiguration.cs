// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of printer (TIC-01).</summary>
internal sealed class PrinterConfiguration : IEntityTypeConfiguration<Printer>
{
    public void Configure(EntityTypeBuilder<Printer> builder)
    {
        builder.ToTable("printers", table =>
        {
            table.HasCheckConstraint("ck_printers_paper_width", "paper_width IN (58, 80)");
            table.HasCheckConstraint("ck_printers_status", "status IN ('ACTIVE','DISABLED')");
        });
        builder.HasKey(printer => printer.Id);
        builder.Property(printer => printer.Id).ValueGeneratedNever();
        builder.Ignore(printer => printer.DomainEvents);
        builder.Ignore(printer => printer.Columns);
        builder.Property(printer => printer.Name).IsRequired().HasMaxLength(120);
        builder.Property(printer => printer.ConnectionType).IsRequired().HasMaxLength(20);
        builder.Property(printer => printer.Address).HasMaxLength(200);
        builder.Property(printer => printer.Codepage).IsRequired().HasMaxLength(20);
        builder.Property(printer => printer.IsActive)
            .HasColumnName("status")
            .HasMaxLength(20)
            .HasConversion(active => active ? "ACTIVE" : "DISABLED", status => status == "ACTIVE");
        builder.HasIndex(printer => printer.BranchId);
    }
}
