// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A physical location of the business (CFG-04). The wizard creates the main one.</summary>
public sealed class Branch : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Branch()
    {
    }

    /// <summary>Gets the unique code of the branch (upper case).</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the street address, if any.</summary>
    public string? Address { get; private set; }

    /// <summary>Gets the phone number, if any.</summary>
    public string? Phone { get; private set; }

    /// <summary>Gets the IANA zone; null inherits the business time zone.</summary>
    public string? Timezone { get; private set; }

    /// <summary>Gets the fiscal establishment code assigned by the tax authority, if any.</summary>
    public string? FiscalEstablishmentCode { get; private set; }

    /// <summary>Gets whether the branch operates.</summary>
    public BranchStatus Status { get; private set; } = BranchStatus.Active;

    /// <summary>Gets a value indicating whether this is the main branch created by the wizard.</summary>
    public bool IsMain { get; private set; }

    /// <summary>Creates the main branch of the installation.</summary>
    /// <param name="code">Branch code; normalized to upper case.</param>
    /// <param name="name">Display name.</param>
    /// <param name="address">Street address; blank is stored as null.</param>
    /// <param name="phone">Phone number; blank is stored as null.</param>
    /// <returns>The new active main branch.</returns>
    public static Branch CreateMain(string code, string name, string? address, string? phone) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            IsMain = true,
        };
}
