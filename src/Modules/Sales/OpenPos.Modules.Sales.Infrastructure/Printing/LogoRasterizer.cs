// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Converts the monochrome logo of the business (PNG) to the ESC/POS raster command <c>GS v 0</c>.</summary>
internal static class LogoRasterizer
{
    /// <summary>Rasterizes the logo to fit the printable width (384 dots for 58 mm, 576 for 80 mm).</summary>
    /// <param name="png">The image.</param>
    /// <param name="paperWidth">58 or 80.</param>
    /// <returns>The command bytes, or empty when the image cannot be decoded.</returns>
    public static byte[] ToCommand(byte[] png, int paperWidth)
    {
        using var source = SkiaSharp.SKBitmap.Decode(png);
        if (source is null || source.Width == 0 || source.Height == 0)
        {
            return [];
        }

        var maxWidth = paperWidth == 58 ? 384 : 576;
        var width = Math.Min(source.Width, maxWidth);
        var height = Math.Max(1, source.Height * width / source.Width);
        using var scaled = source.Resize(new SkiaSharp.SKImageInfo(width, height), SkiaSharp.SKSamplingOptions.Default) ?? source.Copy();
        var bytesPerRow = (width + 7) / 8;
        var data = new byte[bytesPerRow * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = scaled.GetPixel(x, y);
                var dark = pixel.Alpha > 127 && (pixel.Red + pixel.Green + pixel.Blue) / 3 < 128;
                if (dark)
                {
                    data[(y * bytesPerRow) + (x / 8)] |= (byte)(0x80 >> (x % 8));
                }
            }
        }

        var header = new byte[] { 0x1D, 0x76, 0x30, 0x00, (byte)(bytesPerRow & 0xFF), (byte)(bytesPerRow >> 8), (byte)(height & 0xFF), (byte)(height >> 8) };
        return [.. header, .. data];
    }
}
