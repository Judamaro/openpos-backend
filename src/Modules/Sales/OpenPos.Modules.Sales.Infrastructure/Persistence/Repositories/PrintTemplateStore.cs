// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Repositories;

/// <summary>Persistence of the print templates.</summary>
/// <param name="db">The db.</param>
/// <param name="session">The session.</param>
internal sealed class PrintTemplateStore(SalesDbContext db, IDbSession session) : IPrintTemplateRepository
{
    public Task<PrintTemplate?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.PrintTemplates.SingleOrDefaultAsync(template => template.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PrintTemplate>> ListAsync(string? type, int? paperWidth, CancellationToken cancellationToken) =>
        await db.PrintTemplates.AsNoTracking()
            .Where(template => (type == null || template.Type == type) && (paperWidth == null || template.PaperWidth == paperWidth))
            .OrderBy(template => template.Type).ThenBy(template => template.PaperWidth).ThenBy(template => template.Name)
            .ToListAsync(cancellationToken);

    public async Task<PrintTemplate?> FindDefaultAsync(string type, int paperWidth, Guid? registerId, CancellationToken cancellationToken)
    {
        var candidates = await db.PrintTemplates.AsNoTracking()
            .Where(template => template.Type == type && template.PaperWidth == paperWidth && (template.RegisterId == null || template.RegisterId == registerId))
            .ToListAsync(cancellationToken);
        return candidates
            .OrderByDescending(template => template.IsDefault && template.RegisterId == registerId && registerId is not null)
            .ThenByDescending(template => template.IsDefault)
            .ThenByDescending(template => template.RegisterId == registerId && registerId is not null)
            .ThenBy(template => template.Name)
            .FirstOrDefault();
    }

    public Task ClearOtherDefaultsAsync(PrintTemplate template, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            """
            UPDATE sales.print_templates
               SET is_default = false, version = version + 1, updated_at = now()
             WHERE id <> @id AND is_default AND type = @type AND paper_width = @paperWidth
               AND register_id IS NOT DISTINCT FROM @registerId::uuid
            """,
            new { id = template.Id, type = template.Type, paperWidth = template.PaperWidth, registerId = template.RegisterId },
            cancellationToken);

    public void Add(PrintTemplate template) => db.PrintTemplates.Add(template);

    public void Remove(PrintTemplate template) => db.PrintTemplates.Remove(template);
}
