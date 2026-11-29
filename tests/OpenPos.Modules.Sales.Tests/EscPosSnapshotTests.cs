// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>
/// Snapshots of the ESC/POS output of every default template and width (TIC-01): <c>Printing/Snapshots/*.hex</c> holds one line per printed line (the
/// bytes in hex, then the text). Regenerate with <c>OPENPOS_REGENERATE_GOLDEN=1</c>.
/// </summary>
public sealed class EscPosSnapshotTests
{
    private static readonly ReceiptRenderingService Service = new();

    private static string SnapshotDirectory => Path.Combine(AppContext.BaseDirectory, "Printing", "Snapshots");

    private static string SourceDirectory
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OpenPos.slnx")))
            {
                directory = directory.Parent;
            }

            return Path.Combine(directory!.FullName, "tests", "OpenPos.Modules.Sales.Tests", "Printing", "Snapshots");
        }
    }

    private static string Dump(byte[] bytes)
    {
        var (encoding, _) = CodepageMap.For("CP858");
        var text = new System.Text.StringBuilder();
        var line = new List<byte>();
        foreach (var value in bytes)
        {
            line.Add(value);
            if (value == 0x0A)
            {
                text.AppendLine(Convert.ToHexString([.. line]) + " | " + new string([.. encoding.GetString([.. line]).Where(character => !char.IsControl(character))]));
                line.Clear();
            }
        }

        if (line.Count > 0)
        {
            text.AppendLine(Convert.ToHexString([.. line]) + " |");
        }

        return text.ToString();
    }

    private static void Check(string name, byte[] bytes)
    {
        var actual = Dump(bytes);
        if (Environment.GetEnvironmentVariable("OPENPOS_REGENERATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(SourceDirectory);
            Directory.CreateDirectory(SnapshotDirectory);
            File.WriteAllText(Path.Combine(SourceDirectory, name + ".hex"), actual);
            File.WriteAllText(Path.Combine(SnapshotDirectory, name + ".hex"), actual);
        }

        Assert.Equal(File.ReadAllText(Path.Combine(SnapshotDirectory, name + ".hex")), actual);
    }

    public static TheoryData<string> Templates() => [.. DefaultTemplates.All.Select(template => template.Name)];

    [Theory]
    [MemberData(nameof(Templates))]
    public void Preview_WithDefaultTemplate_MatchesTheSnapshotAndTheColumnWidth(string name)
    {
        var template = DefaultTemplates.All.Single(candidate => candidate.Name == name);
        var profile = new PrinterProfile(template.Width, "CP858");

        var preview = Service.Preview(template.Type, template.Body, profile);

        Assert.True(preview.IsSuccess, preview.IsFailure ? preview.Error.Detail : string.Empty);
        Assert.All(preview.Value.Text.Split('\n').Where(line => !line.StartsWith("[QR]", StringComparison.Ordinal)), line => Assert.True(line.Length <= profile.Columns, $"'{line}' is wider than {profile.Columns}"));
        Check(name.Replace(' ', '_').Replace('.', '_'), Convert.FromBase64String(preview.Value.EscposBase64));
    }

    [Fact]
    public void RenderEscPos_WithAccents_EncodesNAndAInCp858()
    {
        var receipt = SampleData.Receipt();
        var template = DefaultTemplates.All.Single(candidate => candidate.Name == "Ticket 80 mm");

        var bytes = Service.RenderEscPos(receipt, template.Body, new PrinterProfile(80, "CP858"), null).Value;

        Assert.Contains((byte)0xA4, bytes); // n with tilde (Peña, Núñez)
        Assert.Contains((byte)0xA0, bytes); // a with acute (Bogotá)
        Assert.Equal(new byte[] { 0x1B, 0x40, 0x1B, 0x74, 19 }, bytes[..5]);
    }

    [Fact]
    public void RenderEscPos_WithCp437_UsesTheCodepageTable()
    {
        var template = DefaultTemplates.All.Single(candidate => candidate.Name == "Ticket 58 mm");

        var bytes = Service.RenderEscPos(SampleData.Receipt(), template.Body, new PrinterProfile(58, "CP437"), null).Value;

        Assert.Equal(0, bytes[4]);
        Assert.Contains((byte)0xA4, bytes);
    }

    [Fact]
    public void RenderEscPos_WithDrawerMethod_EmitsTheCutAndTheDrawerPulse()
    {
        var template = DefaultTemplates.All.Single(candidate => candidate.Name == "Ticket 80 mm");

        var bytes = Service.RenderEscPos(SampleData.Receipt(), template.Body, PrinterProfile.Default, null).Value;

        Assert.True(bytes.AsSpan().IndexOf(new byte[] { 0x1B, 0x70, 0x00, 0x19, 0xFA }) >= 0);
        Assert.Equal(new byte[] { 0x1D, 0x56, 0x42, 0x00 }, bytes[^4..]);
    }

    [Fact]
    public void RenderEscPos_WithACopyOrAVoidedSale_NeverPulsesTheDrawer()
    {
        var template = DefaultTemplates.All.Single(candidate => candidate.Name == "Ticket 80 mm");
        var copy = SampleData.Receipt() with { IsCopy = true, ReprintNumber = 1, ReprintedAt = DateTimeOffset.UtcNow };
        var voided = SampleData.Receipt() with { IsVoided = true, VoidLegend = "ANULADA", Status = "VOIDED" };

        foreach (var document in new[] { copy, voided })
        {
            var bytes = Service.RenderEscPos(document, template.Body, PrinterProfile.Default, null).Value;
            Assert.True(bytes.AsSpan().IndexOf(new byte[] { 0x1B, 0x70, 0x00, 0x19, 0xFA }) < 0);
        }
    }

    [Fact]
    public void RenderText_WithCopyOfVoidedSale_ShowsBothLegends()
    {
        var template = DefaultTemplates.All.Single(candidate => candidate.Name == "Ticket 80 mm");
        var document = SampleData.Receipt() with { IsVoided = true, VoidLegend = "ANULADA", IsCopy = true, ReprintNumber = 2, ReprintedAt = DateTimeOffset.UtcNow };

        var text = Service.RenderText(document, template.Body, PrinterProfile.Default).Value;

        Assert.Contains("ANULADA", text);
        Assert.Contains("COPIA No. 2", text);
        Assert.Contains("A-1024", text);
    }

    [Fact]
    public void RenderEscPos_WithPrintedLogo_EmitsTheRasterCommand()
    {
        using var bitmap = new SkiaSharp.SKBitmap(64, 16);
        bitmap.Erase(SkiaSharp.SKColors.Black);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        var png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
        var template = DefaultTemplates.All.Single(candidate => candidate.Name == "Ticket 58 mm");

        var bytes = Service.RenderEscPos(SampleData.Receipt(), template.Body, new PrinterProfile(58, "CP858"), png).Value;

        Assert.True(bytes.AsSpan().IndexOf(new byte[] { 0x1D, 0x76, 0x30, 0x00, 8, 0, 16, 0 }) >= 0);
    }

    [Fact]
    public void Preview_WithBrokenSyntax_ReturnsTemplateInvalid()
    {
        var result = Service.Preview("RECEIPT", "{{#a}} never closed", PrinterProfile.Default);

        Assert.Equal("TEMPLATE_INVALID", result.Error.Code);
    }
}
