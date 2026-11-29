// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Strategy that turns laid out operations into the language of a printer (ESC/POS) or plain text.</summary>
internal interface ITicketRenderer
{
    /// <summary>Renders the operations.</summary>
    /// <param name="ops">The laid out operations.</param>
    /// <param name="profile">The paper width and codepage.</param>
    /// <param name="logoPng">The monochrome logo, if any.</param>
    /// <returns>The bytes.</returns>
    byte[] Render(IReadOnlyList<PrintOp> ops, PrinterProfile profile, byte[]? logoPng);
}
