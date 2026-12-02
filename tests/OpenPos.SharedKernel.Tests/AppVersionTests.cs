// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class AppVersionTests
{
    [Fact]
    public void Parse_WithPreReleaseAndCommit_SplitsVersionAndCommit()
    {
        var (version, commit, informational) = AppVersion.Parse("0.1.0-alpha.0.3+abc123");

        Assert.Equal("0.1.0-alpha.0.3", version);
        Assert.Equal("abc123", commit);
        Assert.Equal("0.1.0-alpha.0.3+abc123", informational);
    }

    [Fact]
    public void Parse_WithoutPlus_HasNoCommit()
    {
        var (version, commit, informational) = AppVersion.Parse("1.2.0");

        Assert.Equal("1.2.0", version);
        Assert.Null(commit);
        Assert.Equal("1.2.0", informational);
    }

    [Fact]
    public void Parse_WithEmptyMetadata_HasNoCommit()
    {
        var (version, commit, _) = AppVersion.Parse("1.2.0+");

        Assert.Equal("1.2.0", version);
        Assert.Null(commit);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Parse_WithBlank_ReturnsUnknown(string? value)
    {
        var (version, commit, informational) = AppVersion.Parse(value);

        Assert.Equal("unknown", version);
        Assert.Null(commit);
        Assert.Equal("unknown", informational);
    }

    [Fact]
    public void Current_IsNeverBlank()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppVersion.Version));
        Assert.DoesNotContain('+', AppVersion.Version);
    }
}
