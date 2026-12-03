// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Tests;

public sealed class CoreVersionTests
{
    [Theory]
    [InlineData("1.2.0", "1.1.9", true)]
    [InlineData("1.0.0", "1.0.0-rc.1", true)]
    [InlineData("1.0.0-rc.2", "1.0.0-rc.1", true)]
    [InlineData("1.0.0-rc.1", "1.0.0", false)]
    [InlineData("1.0.0-alpha.0.10", "1.0.0-alpha.0.9", true)]
    [InlineData("1.0.0-beta", "1.0.0-alpha.9", true)]
    [InlineData("1.0.0+abc", "1.0.0+def", false)]
    [InlineData("0.1.0-alpha.0.3+abc123", "0.1.0-alpha.0.3", false)]
    [InlineData("2.0.0", "10.0.0", false)]
    [InlineData("999.0.0", "0.1.0-alpha.0.3+abc", true)]
    public void IsNewer_ComparesBySemVerPrecedence(string candidate, string running, bool expected) =>
        Assert.Equal(expected, CoreVersion.IsNewer(candidate, running));

    [Theory]
    [InlineData("unknown", "1.0.0")]
    [InlineData("1.0.0", "unknown")]
    [InlineData("", "1.0.0")]
    [InlineData(null, "1.0.0")]
    [InlineData("not-a-version", "1.0.0")]
    public void IsNewer_WithAVersionThatCannotBeRead_IsNeverNewer(string? candidate, string running) =>
        Assert.False(CoreVersion.IsNewer(candidate, running));
}
