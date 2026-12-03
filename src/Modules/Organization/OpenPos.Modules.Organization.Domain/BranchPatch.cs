// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Partial update of a branch. Null means "unchanged"; an empty string clears an optional text. The code is immutable.</summary>
/// <param name="Name">New display name.</param>
/// <param name="Address">New street address.</param>
/// <param name="Phone">New phone number.</param>
/// <param name="Timezone">New IANA zone; empty inherits the business time zone.</param>
/// <param name="FiscalEstablishmentCode">New fiscal establishment code.</param>
public sealed record BranchPatch(
    string? Name = null,
    string? Address = null,
    string? Phone = null,
    string? Timezone = null,
    string? FiscalEstablishmentCode = null);
