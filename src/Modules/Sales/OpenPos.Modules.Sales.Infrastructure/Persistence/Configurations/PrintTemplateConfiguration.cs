// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>EF Core mapping of print template (TIC-01 RN-3).</summary>
internal sealed class PrintTemplateConfiguration : IEntityTypeConfiguration<PrintTemplate>
{
    public void Configure(EntityTypeBuilder<PrintTemplate> builder)
    {
        builder.ToTable("print_templates", table =>
        {
            table.HasCheckConstraint("ck_print_templates_type", "type IN ('RECEIPT','Z_REPORT','CASH_MOVEMENT','KITCHEN')");
            table.HasCheckConstraint("ck_print_templates_paper_width", "paper_width IN (58, 80)");
        });
        builder.HasKey(template => template.Id);
        builder.Property(template => template.Id).ValueGeneratedNever();
        builder.Ignore(template => template.DomainEvents);
        builder.Property(template => template.Type).IsRequired().HasMaxLength(20);
        builder.Property(template => template.Name).IsRequired().HasMaxLength(120);
        builder.Property(template => template.Body).IsRequired();

        // One default per type, width and register (and one global default per type and width).
        builder.HasIndex(template => new { template.Type, template.PaperWidth }).IsUnique().HasFilter("is_default AND register_id IS NULL");
        builder.HasIndex(template => new { template.Type, template.PaperWidth, template.RegisterId }).IsUnique().HasFilter("is_default AND register_id IS NOT NULL");
    }
}
