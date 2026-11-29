// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Security;

/// <summary>Answers whether a permission requires a supervisor override, based on <see cref="PermissionCodes"/>.</summary>
internal sealed class SensitivePermissionCatalog : ISensitivePermissionCatalog
{
    /// <inheritdoc />
    public bool IsSensitive(string permission) => PermissionCodes.IsSensitive(permission);
}
