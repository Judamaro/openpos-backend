// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>Response model: print template.</summary>
/// <param name="Id">The id.</param>
/// <param name="Type">RECEIPT, Z_REPORT, CASH_MOVEMENT or KITCHEN.</param>
/// <param name="Name">The name.</param>
/// <param name="Body">The Mustache body.</param>
/// <param name="IsDefault">Whether it is the default of its type, width and register.</param>
/// <param name="PaperWidth">58 or 80 mm.</param>
/// <param name="RegisterId">The register, or null for every register.</param>
/// <param name="Version">The version.</param>
public sealed record PrintTemplateDto(Guid Id, string Type, string Name, string Body, bool IsDefault, int PaperWidth, Guid? RegisterId, int Version) : IVersioned
{
    /// <summary>Maps a template.</summary>
    /// <param name="template">The template.</param>
    /// <returns>The DTO.</returns>
    public static PrintTemplateDto From(PrintTemplate template) =>
        new(template.Id, template.Type, template.Name, template.Body, template.IsDefault, template.PaperWidth, template.RegisterId, template.Version);
}
