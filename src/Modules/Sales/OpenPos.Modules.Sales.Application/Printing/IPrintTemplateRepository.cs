// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>Persistence port of the print templates.</summary>
public interface IPrintTemplateRepository
{
    /// <summary>The template (tracked), or null.</summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The template.</returns>
    Task<PrintTemplate?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The templates, optionally by type and paper width.</summary>
    /// <param name="type">The type filter.</param>
    /// <param name="paperWidth">The paper width filter.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The templates.</returns>
    Task<IReadOnlyList<PrintTemplate>> ListAsync(string? type, int? paperWidth, CancellationToken cancellationToken);

    /// <summary>
    /// The template to print with: the default of the register for the type and width, else the global default, else any template of that type
    /// and width, else null.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="paperWidth">The paper width.</param>
    /// <param name="registerId">The register of the sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The template.</returns>
    Task<PrintTemplate?> FindDefaultAsync(string type, int paperWidth, Guid? registerId, CancellationToken cancellationToken);

    /// <summary>Clears the default flag of the other templates with the same type, width and register.</summary>
    /// <param name="template">The template that becomes the default.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task ClearOtherDefaultsAsync(PrintTemplate template, CancellationToken cancellationToken);

    /// <summary>Adds a template.</summary>
    /// <param name="template">The template.</param>
    void Add(PrintTemplate template);

    /// <summary>Removes a template.</summary>
    /// <param name="template">The template.</param>
    void Remove(PrintTemplate template);
}
