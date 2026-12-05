// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class WebhookRetryPolicyTests
{
    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 120)]
    [InlineData(3, 600)]
    [InlineData(4, 3600)]
    [InlineData(5, 21600)]
    [InlineData(6, 86400)]
    public void BaseDelay_FollowsTheSchedule(int attemptsMade, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), WebhookRetryPolicy.BaseDelay(attemptsMade));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(0)]
    public void BaseDelay_OutsideTheSchedule_IsNull(int attemptsMade)
    {
        Assert.Null(WebhookRetryPolicy.BaseDelay(attemptsMade));
        Assert.Null(WebhookRetryPolicy.DelayAfterFailure(attemptsMade, 0.5));
    }

    [Fact]
    public void DelayAfterFailure_StaysWithinPlusOrMinus20Percent()
    {
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            var nominal = WebhookRetryPolicy.BaseDelay(attempt)!.Value;
            var shortest = WebhookRetryPolicy.DelayAfterFailure(attempt, 0)!.Value;
            var longest = WebhookRetryPolicy.DelayAfterFailure(attempt, 0.999999)!.Value;

            Assert.Equal(nominal * 0.8, shortest);
            Assert.True(longest <= nominal * 1.2);
            Assert.True(longest > nominal * 1.19);
        }
    }

    [Fact]
    public void DelayAfterFailure_WithTheMiddleOfTheRange_HasNoJitter()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), WebhookRetryPolicy.DelayAfterFailure(1, 0.5));
    }

    [Fact]
    public void DelayAfterFailure_WithRandomInput_NeverLeavesTheBounds()
    {
        var random = new Random(1234);
        for (var index = 0; index < 1000; index++)
        {
            var attempt = random.Next(1, 7);
            var nominal = WebhookRetryPolicy.BaseDelay(attempt)!.Value;
            var delay = WebhookRetryPolicy.DelayAfterFailure(attempt, random.NextDouble())!.Value;

            Assert.InRange(delay.TotalSeconds, nominal.TotalSeconds * 0.8, nominal.TotalSeconds * 1.2);
        }
    }

    [Fact]
    public void MaxAttempts_IsSeven()
    {
        Assert.Equal(7, WebhookRetryPolicy.MaxAttempts);
    }
}
