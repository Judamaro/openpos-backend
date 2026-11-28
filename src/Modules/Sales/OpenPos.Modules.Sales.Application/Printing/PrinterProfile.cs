// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>What the renderer needs to know about the printer: the paper width and the codepage.</summary>
/// <param name="PaperWidth">The paper width in millimetres (58 or 80).</param>
/// <param name="Codepage">The codepage (CP858 by default).</param>
public sealed record PrinterProfile(int PaperWidth, string Codepage)
{
    /// <summary>The profile used when the client names no printer: 80 mm and CP858.</summary>
    public static PrinterProfile Default { get; } = new(80, PrintTemplateTypes.DefaultCodepage);

    /// <summary>Characters per line: 32 for 58 mm, 48 for 80 mm.</summary>
    public int Columns => PrintTemplateTypes.ColumnsFor(PaperWidth);
}
