// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class FieldChangeTests
{
    [Fact]
    public void Constructor_WithDecimalValues_StoresInvariantStrings()
    {
        var change = new FieldChange("rate", 0.19m, 0.2m);

        Assert.Equal("0.19", change.Old);
        Assert.Equal("0.2", change.New);
    }

    [Fact]
    public void Serialization_OfADecimalChange_NeverWritesAJsonNumber()
    {
        var json = JsonSerializer.Serialize(new FieldChange("cash_rounding_increment", null, 50m));

        Assert.Contains("\"New\":\"50\"", json);
    }

    [Fact]
    public void Deserialization_RoundTripsTheChange()
    {
        var json = JsonSerializer.Serialize(new FieldChange("name", "a", "b"));

        var change = JsonSerializer.Deserialize<FieldChange>(json)!;

        Assert.Equal("name", change.Field);
        Assert.Equal("a", change.Old?.ToString());
    }
}
