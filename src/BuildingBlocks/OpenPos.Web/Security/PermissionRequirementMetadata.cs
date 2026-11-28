// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>The endpoint requires this permission (spec CFG-02). Evaluated centrally; handlers never inspect roles.</summary>
/// <param name="Permission">The required permission code.</param>
public sealed record PermissionRequirementMetadata(string Permission);
