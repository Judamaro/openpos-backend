// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class EventTypePatternTests
{
    [Theory]
    [InlineData("sale.completed", "sale.completed", true)]
    [InlineData("sale.completed", "sale.voided", false)]
    [InlineData("sale.*", "sale.completed", true)]
    [InlineData("sale.*", "sale.voided", true)]
    [InlineData("sale.*", "sales.completed", false)]
    [InlineData("sale.*", "purchase_order.approved", false)]
    [InlineData("purchase_order.*", "purchase_order.approved", true)]
    [InlineData("*", "anything.at_all", true)]
    [InlineData("sale", "sale.completed", false)]
    public void Matches_FollowsExactPrefixAndAllRules(string pattern, string eventType, bool expected)
    {
        Assert.Equal(expected, EventTypePattern.Matches(pattern, eventType));
    }

    [Fact]
    public void MatchesAny_WithSeveralPatterns_IsTrueWhenOneMatches()
    {
        Assert.True(EventTypePattern.MatchesAny(["customer.*", "sale.completed"], "sale.completed"));
        Assert.False(EventTypePattern.MatchesAny(["customer.*", "sale.completed"], "sale.voided"));
    }

    [Theory]
    [InlineData("*", true)]
    [InlineData("sale.*", true)]
    [InlineData("sale.completed", false)]
    public void IsWildcard_RecognizesStarPatterns(string pattern, bool expected)
    {
        Assert.Equal(expected, EventTypePattern.IsWildcard(pattern));
    }
}
