// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>What a <see cref="PrintOp"/> does.</summary>
internal enum PrintOpKind
{
    /// <summary>A line of text (may wrap).</summary>
    Text,

    /// <summary>Left and right text on one line.</summary>
    Columns,

    /// <summary>A horizontal rule.</summary>
    Rule,

    /// <summary>Cut the paper.</summary>
    Cut,

    /// <summary>Open the cash drawer.</summary>
    Drawer,

    /// <summary>A QR code.</summary>
    Qr,

    /// <summary>The monochrome logo.</summary>
    Logo,
}
