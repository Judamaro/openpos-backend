// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Body of POST /branches.</summary>
/// <param name="Code">Unique code, 2 to 10 characters of A-Z, 0-9 and -.</param>
/// <param name="Name">Display name.</param>
/// <param name="Address">Street address.</param>
/// <param name="Phone">Phone number.</param>
/// <param name="Timezone">IANA zone; omitted inherits the business time zone.</param>
/// <param name="FiscalEstablishmentCode">Fiscal establishment code.</param>
public sealed record CreateBranchRequest(string? Code, string? Name, string? Address, string? Phone, string? Timezone, string? FiscalEstablishmentCode);

/// <summary>Body of PATCH /branches/{id}; the code is immutable. Omitted fields are unchanged and an empty string clears an optional text.</summary>
/// <param name="Name">New display name.</param>
/// <param name="Address">New street address.</param>
/// <param name="Phone">New phone number.</param>
/// <param name="Timezone">New IANA zone.</param>
/// <param name="FiscalEstablishmentCode">New fiscal establishment code.</param>
public sealed record UpdateBranchRequest(string? Name, string? Address, string? Phone, string? Timezone, string? FiscalEstablishmentCode);

/// <summary>Body of POST /registers.</summary>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="Code">Code, unique within the branch.</param>
/// <param name="Name">Display name.</param>
/// <param name="TicketPrefix">Ticket prefix, unique among all registers.</param>
/// <param name="NextTicketNumber">First ticket number (at least 1).</param>
/// <param name="DefaultPrinterId">Default receipt printer.</param>
public sealed record CreateRegisterRequest(Guid? BranchId, string? Code, string? Name, string? TicketPrefix, long? NextTicketNumber, Guid? DefaultPrinterId);

/// <summary>Body of PATCH /registers/{id}; omitted fields are unchanged.</summary>
/// <param name="Name">New display name.</param>
/// <param name="TicketPrefix">New ticket prefix.</param>
/// <param name="NextTicketNumber">New next ticket number; it can only go up.</param>
/// <param name="DefaultPrinterId">New default printer; the empty GUID clears it.</param>
public sealed record UpdateRegisterRequest(string? Name, string? TicketPrefix, long? NextTicketNumber, Guid? DefaultPrinterId);
