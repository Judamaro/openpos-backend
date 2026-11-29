// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Printing;

/// <summary>The types of print templates (TIC-01 model) and the paper widths, codepages and connections the printers support.</summary>
public static class PrintTemplateTypes
{
    /// <summary>The sale receipt.</summary>
    public const string Receipt = "RECEIPT";

    /// <summary>The Z report of a cash session.</summary>
    public const string ZReport = "Z_REPORT";

    /// <summary>The voucher of a cash movement.</summary>
    public const string CashMovement = "CASH_MOVEMENT";

    /// <summary>The kitchen order (Fase 2).</summary>
    public const string Kitchen = "KITCHEN";

    /// <summary>Every template type.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string> { Receipt, ZReport, CashMovement, Kitchen };

    /// <summary>The paper widths in millimetres: 58 is 32 columns, 80 is 48 columns.</summary>
    public static readonly IReadOnlySet<int> PaperWidths = new HashSet<int> { 58, 80 };

    /// <summary>The codepages the ESC/POS renderer can select (<c>ESC t</c>).</summary>
    public static readonly IReadOnlySet<string> Codepages = new HashSet<string> { "CP437", "CP850", "CP858", "CP860", "CP863", "CP865", "CP1252" };

    /// <summary>The connection types of a printer.</summary>
    public static readonly IReadOnlySet<string> Connections = new HashSet<string> { "USB", "NETWORK", "BLUETOOTH", "SERIAL", "BROWSER" };

    /// <summary>The default codepage.</summary>
    public const string DefaultCodepage = "CP858";

    /// <summary>Columns of a paper width: 32 for 58 mm, 48 for 80 mm.</summary>
    /// <param name="paperWidth">The width in millimetres.</param>
    /// <returns>The number of characters per line.</returns>
    public static int ColumnsFor(int paperWidth) => paperWidth == 58 ? 32 : 48;
}
