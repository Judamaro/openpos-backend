// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>The outcome of processing an uploaded logo.</summary>
/// <param name="ContentType">Detected content type of the original.</param>
/// <param name="MonochromePng">Monochrome PNG for thermal printers, or null for SVG.</param>
/// <param name="MonochromeWidth">Width in pixels of the monochrome PNG, or null.</param>
public sealed record ProcessedLogo(string ContentType, byte[]? MonochromePng, int? MonochromeWidth);
