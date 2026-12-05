// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class SemanticVersionTests
{
    private static SemanticVersion V(string text)
    {
        Assert.True(SemanticVersion.TryParse(text, out var version), text);
        return version;
    }

    [Theory]
    [InlineData("1.0.0", "2.0.0")]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.0.0-alpha", "1.0.0")]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [InlineData("1.0.0-alpha.beta", "1.0.0-beta")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
    [InlineData("1.0.0-beta.11", "1.0.0-rc.1")]
    [InlineData("1.0.0-rc.1", "1.0.0")]
    public void Precedence_FollowsTheSemVerSpecification(string lower, string higher)
    {
        Assert.True(V(lower) < V(higher));
        Assert.True(V(higher) > V(lower));
    }

    [Fact]
    public void BuildMetadata_IsIgnoredByPrecedence() => Assert.Equal(0, V("1.0.0+abc").CompareTo(V("1.0.0+def")));

    [Theory]
    [InlineData("1")]
    [InlineData("1.0")]
    [InlineData("01.0.0")]
    [InlineData("1.0.0-")]
    [InlineData("1.0.0-01")]
    [InlineData("v1.0.0")]
    [InlineData("")]
    public void TryParse_RejectsWhatIsNotSemVer(string text) => Assert.False(SemanticVersion.TryParse(text, out _));
}

public sealed class VersionRangeTests
{
    private static bool Satisfies(string range, string version)
    {
        Assert.True(VersionRange.TryParse(range, out var parsed), range);
        Assert.True(SemanticVersion.TryParse(version, out var v), version);
        return parsed.Satisfies(v);
    }

    [Theory]
    [InlineData(">=0.5.0 <1.0.0", "0.5.0", true)]
    [InlineData(">=0.5.0 <1.0.0", "0.9.9", true)]
    [InlineData(">=0.5.0 <1.0.0", "1.0.0", false)]
    [InlineData(">=0.5.0 <1.0.0", "0.4.9", false)]
    [InlineData(">0.5.0", "0.5.0", false)]
    [InlineData(">0.5.0", "0.5.1", true)]
    [InlineData("<=2.0.0", "2.0.0", true)]
    [InlineData("<=2.0.0", "2.0.1", false)]
    [InlineData("=1.2.3", "1.2.3", true)]
    [InlineData("1.2.3", "1.2.4", false)]
    [InlineData("^1.2.3", "1.9.0", true)]
    [InlineData("^1.2.3", "2.0.0", false)]
    [InlineData("^1.2.3", "1.2.2", false)]
    [InlineData("^0.2.3", "0.2.9", true)]
    [InlineData("^0.2.3", "0.3.0", false)]
    [InlineData("^0.0.3", "0.0.3", true)]
    [InlineData("^0.0.3", "0.0.4", false)]
    [InlineData("~1.2.3", "1.2.9", true)]
    [InlineData("~1.2.3", "1.3.0", false)]
    [InlineData("^1", "1.5.0", true)]
    [InlineData("~1.2", "1.2.7", true)]
    [InlineData("*", "9.9.9", true)]
    public void Satisfies_ChecksEveryComparator(string range, string version, bool expected) =>
        Assert.Equal(expected, Satisfies(range, version));

    [Theory]
    [InlineData(">=1.0.0 <2.0.0", "1.0.0-rc.1", false)]
    [InlineData("<1.0.0", "1.0.0-rc.1", true)]
    [InlineData(">=1.0.0-rc.1", "1.0.0-rc.2", true)]
    [InlineData(">=1.0.0-rc.1", "1.0.0", true)]
    [InlineData("^1.0.0-beta.1", "1.0.0-beta.2", true)]
    public void Satisfies_UsesPrereleasePrecedence(string range, string version, bool expected) =>
        Assert.Equal(expected, Satisfies(range, version));

    [Theory]
    [InlineData("")]
    [InlineData(">=")]
    [InlineData(">=1.0.0 || <0.5.0")]
    [InlineData("latest")]
    [InlineData("1.2.3.4")]
    public void TryParse_RejectsInvalidRanges(string text) => Assert.False(VersionRange.TryParse(text, out _));

    [Theory]
    [InlineData(">=0.5.0 <1.0.0", "0.0.0-alpha.0.57", false)]
    [InlineData(">=0.0.0 <1.0.0", "0.0.0-alpha.0.57", true)]
    [InlineData(">=0.4.0 <1.0.0", "0.4.1-alpha.0.3", true)]
    [InlineData(">=0.4.0 <1.0.0", "0.5.0", true)]
    [InlineData(">=9.0.0", "0.4.1-alpha.0.3", false)]
    [InlineData("<0.0.1", "0.0.0-alpha.0.9", true)]
    [InlineData(">=0.0.0", "unknown", true)]
    public void IsCompatibleWithCore_ComparesADevelopmentBuildWithoutItsPrerelease(string range, string core, bool expected)
    {
        Assert.True(VersionRange.TryParse(range, out var parsed));
        Assert.Equal(expected, VersionRange.IsCompatibleWithCore(parsed, core));
    }
}
