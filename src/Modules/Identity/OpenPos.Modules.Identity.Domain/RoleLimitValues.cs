// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Numeric limits of a role (spec CFG-02 RN-7). A null value means unlimited.</summary>
/// <param name="MaxDiscountPercent">The largest discount percentage the role may apply without an override, or null for no limit.</param>
/// <param name="MaxVoidAmount">The largest sale amount the role may void without an override, or null for no limit.</param>
[JsonConverter(typeof(RoleLimitValuesJsonConverter))]
public sealed record RoleLimitValues(decimal? MaxDiscountPercent, decimal? MaxVoidAmount)
{
    /// <summary>Gets the limits of a role that has none.</summary>
    public static RoleLimitValues Unlimited { get; } = new(null, null);
}
