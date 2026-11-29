// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>A sample rendering of a template (POST /print-templates/{id}/preview).</summary>
/// <param name="Columns">Characters per line.</param>
/// <param name="Text">The text rendering.</param>
/// <param name="EscposBase64">The ESC/POS bytes in Base64.</param>
public sealed record TemplatePreview(int Columns, string Text, string EscposBase64);
