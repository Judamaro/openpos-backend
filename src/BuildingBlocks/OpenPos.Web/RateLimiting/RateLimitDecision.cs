// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.RateLimiting;

/// <summary>Outcome of counting a request against a rate limit.</summary>
/// <param name="Allowed">Whether the request may proceed.</param>
/// <param name="Limit">Requests allowed per window.</param>
/// <param name="Remaining">Requests left in the window.</param>
/// <param name="ResetSeconds">Seconds until the window resets.</param>
public sealed record RateLimitDecision(bool Allowed, int Limit, int Remaining, int ResetSeconds);
