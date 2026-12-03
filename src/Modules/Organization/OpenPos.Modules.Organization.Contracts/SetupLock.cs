// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Contracts;

/// <summary>
/// Key of the transaction-scoped advisory lock (<c>pg_advisory_xact_lock</c>) that serializes everything that can complete the installation: the setup
/// wizard and <c>pos import-full</c>. Whoever takes it must read the setup state only after taking it.
/// </summary>
public static class SetupLock
{
    /// <summary>"OPOSSETP" as a bigint.</summary>
    public const long Key = 0x4F504F5353455450;
}
