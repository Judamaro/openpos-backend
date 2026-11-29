// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>One step of a print job. <paramref name="Text"/> may carry <see cref="PrintMarkers.BoldOn"/> and <see cref="PrintMarkers.BoldOff"/>.</summary>
/// <param name="Kind">What it does.</param>
/// <param name="Text">The text, or the QR content, or the left column.</param>
/// <param name="Right">The right column.</param>
/// <param name="Align">The alignment of a text line.</param>
/// <param name="Big">Whether the line is printed double size.</param>
/// <param name="Bold">Whether a columns row is bold.</param>
internal sealed record PrintOp(PrintOpKind Kind, string Text = "", string Right = "", PrintAlign Align = PrintAlign.Left, bool Big = false, bool Bold = false);
