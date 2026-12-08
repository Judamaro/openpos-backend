// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>Lifecycle of a customer record.</summary>
public enum CustomerStatus
{
    /// <summary>The customer holds its personal data and can be changed.</summary>
    Active,

    /// <summary>The personal data was erased (CLI-01 RN-6); only the id remains.</summary>
    Anonymized,

    /// <summary>The customer was merged into another one (OFF-03): the record stays for the history but it is no longer offered or changed.</summary>
    Archived,
}
