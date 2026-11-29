// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>
/// Logo handling with SkiaSharp (CFG-01 RN-4). The type is detected from the content, not from the declared content type.
/// PNG and JPEG are rendered to a 384 px wide, 1-bit-style black and white PNG (Otsu threshold over a white background) for thermal
/// printers. SVG is stored as is: SkiaSharp alone cannot rasterize SVG (that needs Svg.Skia), so no monochrome version exists for it;
/// it is checked to be a well-formed SVG without scripts.
/// </summary>
internal sealed partial class SkiaLogoProcessor : ILogoProcessor
{
    /// <summary>Width in pixels of the monochrome logo.</summary>
    public const int MonochromeWidth = 384;

    /// <inheritdoc />
    public Result<ProcessedLogo> Process(ReadOnlyMemory<byte> content)
    {
        var bytes = content.Span;
        if (IsPng(bytes))
        {
            return Rasterize(content, "image/png");
        }

        if (IsJpeg(bytes))
        {
            return Rasterize(content, "image/jpeg");
        }

        if (LooksLikeSvg(bytes))
        {
            return IsSafeSvg(bytes)
                ? new ProcessedLogo("image/svg+xml", null, null)
                : Invalid("The SVG must be well formed and must not contain scripts");
        }

        return Invalid("The logo must be a PNG, JPG or SVG image");
    }

    private static Result<ProcessedLogo> Rasterize(ReadOnlyMemory<byte> content, string contentType)
    {
        try
        {
            using var source = SKBitmap.Decode(content.ToArray());
            if (source is null || source.Width <= 0 || source.Height <= 0)
            {
                return Invalid("The image could not be decoded");
            }

            var height = Math.Max(1, (int)Math.Round(source.Height * (double)MonochromeWidth / source.Width));
            var info = new SKImageInfo(MonochromeWidth, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var scaled = new SKBitmap(info);
            using (var canvas = new SKCanvas(scaled))
            {
                canvas.Clear(SKColors.White);
                using var image = SKImage.FromBitmap(source);
                canvas.DrawImage(image, SKRect.Create(MonochromeWidth, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
            }

            var gray = new byte[MonochromeWidth * height];
            var pixels = scaled.Pixels;
            for (var index = 0; index < pixels.Length; index++)
            {
                var pixel = pixels[index];
                gray[index] = (byte)((pixel.Red * 299 + pixel.Green * 587 + pixel.Blue * 114) / 1000);
            }

            var threshold = OtsuThreshold(gray);
            var output = new SKColor[gray.Length];
            for (var index = 0; index < gray.Length; index++)
            {
                output[index] = gray[index] > threshold ? SKColors.White : SKColors.Black;
            }

            using var mono = new SKBitmap(new SKImageInfo(MonochromeWidth, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
            mono.Pixels = output;
            using var monoImage = SKImage.FromBitmap(mono);
            using var encoded = monoImage.Encode(SKEncodedImageFormat.Png, 100);
            return new ProcessedLogo(contentType, encoded.ToArray(), MonochromeWidth);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return Invalid("The image could not be decoded");
        }
    }

    /// <summary>Otsu's method: the threshold that maximizes the variance between the dark and the light class.</summary>
    /// <param name="gray">Gray levels (0 to 255) of every pixel.</param>
    /// <returns>The gray level that separates dark from light pixels.</returns>
    internal static int OtsuThreshold(ReadOnlySpan<byte> gray)
    {
        Span<int> histogram = stackalloc int[256];
        foreach (var value in gray)
        {
            histogram[value]++;
        }

        double total = gray.Length;
        double sumAll = 0;
        for (var level = 0; level < 256; level++)
        {
            sumAll += level * (double)histogram[level];
        }

        double sumBackground = 0;
        double weightBackground = 0;
        double best = -1;
        var threshold = 127;
        for (var t = 0; t < 256; t++)
        {
            weightBackground += histogram[t];
            if (weightBackground == 0)
            {
                continue;
            }

            var weightForeground = total - weightBackground;
            if (weightForeground == 0)
            {
                break;
            }

            sumBackground += t * (double)histogram[t];
            var meanBackground = sumBackground / weightBackground;
            var meanForeground = (sumAll - sumBackground) / weightForeground;
            var between = weightBackground * weightForeground * (meanBackground - meanForeground) * (meanBackground - meanForeground);
            if (between > best)
            {
                best = between;
                threshold = t;
            }
        }

        return threshold;
    }

    private static bool IsPng(ReadOnlySpan<byte> b) =>
        b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A;

    private static bool IsJpeg(ReadOnlySpan<byte> b) => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;

    private static bool LooksLikeSvg(ReadOnlySpan<byte> b)
    {
        var head = Encoding.UTF8.GetString(b[..Math.Min(b.Length, 1024)]).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
            || ((head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) || head.StartsWith("<!--", StringComparison.Ordinal) || head.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase))
                && head.Contains("<svg", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSafeSvg(ReadOnlySpan<byte> b)
    {
        var text = Encoding.UTF8.GetString(b);
        if (!text.Contains("</svg>", StringComparison.OrdinalIgnoreCase) && !text.TrimEnd().EndsWith("/>", StringComparison.Ordinal))
        {
            return false;
        }

        return !text.Contains("<script", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("javascript:", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("<foreignObject", StringComparison.OrdinalIgnoreCase)
            && !EventHandlerAttribute().IsMatch(text);
    }

    private static Result<ProcessedLogo> Invalid(string detail) => BusinessSettingsErrors.LogoInvalidType(detail);

    [GeneratedRegex(@"\son[a-z]+\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandlerAttribute();
}
