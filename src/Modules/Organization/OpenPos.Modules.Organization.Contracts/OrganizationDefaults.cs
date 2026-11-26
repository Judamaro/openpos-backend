// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

/// <summary>Well-known values other modules may rely on.</summary>
public static class OrganizationDefaults
{
    public const string MainBranchCode = "MAIN";

    public const string DefaultRegisterCode = "CAJA-1";

    public const string DefaultRegisterName = "Caja 1";

    public const string DefaultTicketPrefix = "A-";

    /// <summary>Digits of the zero-padded ticket counter.</summary>
    public const int TicketNumberDigits = 8;
}
