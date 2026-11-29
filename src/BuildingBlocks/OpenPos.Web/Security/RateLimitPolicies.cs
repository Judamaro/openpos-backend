// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Names of the rate limiter policies.</summary>
public static class RateLimitPolicies
{
    /// <summary>Per-IP policy applied to public endpoints.</summary>
    public const string Public = "public";
}
