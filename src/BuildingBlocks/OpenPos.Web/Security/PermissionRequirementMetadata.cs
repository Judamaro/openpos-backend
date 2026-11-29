// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>The endpoint requires this permission (spec CFG-02). Evaluated centrally; handlers never inspect roles.</summary>
/// <param name="Permission">The required permission code.</param>
/// <param name="Alternatives">Other permission codes that also grant access; none for most endpoints.</param>
public sealed record PermissionRequirementMetadata(string Permission, IReadOnlyList<string>? Alternatives = null);
