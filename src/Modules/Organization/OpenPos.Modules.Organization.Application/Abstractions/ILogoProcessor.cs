// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Validates and converts the uploaded logo (PNG, JPG or SVG) and renders the monochrome version for thermal printers.</summary>
public interface ILogoProcessor
{
    /// <summary>
    /// Fails with LOGO_INVALID_TYPE when the bytes are not a PNG, JPEG or SVG image (or cannot be decoded). The monochrome 384 px
    /// wide PNG is null for SVG, which SkiaSharp alone cannot rasterize.
    /// </summary>
    /// <param name="content">The uploaded bytes.</param>
    /// <returns>The processed logo, or LOGO_INVALID_TYPE.</returns>
    OpenPos.SharedKernel.Results.Result<ProcessedLogo> Process(ReadOnlyMemory<byte> content);
}
