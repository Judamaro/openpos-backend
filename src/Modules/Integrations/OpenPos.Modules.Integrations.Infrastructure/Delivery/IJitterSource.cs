// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Delivery;

/// <summary>The randomness behind the jitter of the retry delays, replaceable in tests.</summary>
internal interface IJitterSource
{
    /// <summary>Gets a random number in [0, 1).</summary>
    /// <returns>The number.</returns>
    double NextUnit();
}

/// <summary>The jitter source of the real host.</summary>
internal sealed class RandomJitterSource : IJitterSource
{
    /// <inheritdoc />
    public double NextUnit() => Random.Shared.NextDouble();
}
