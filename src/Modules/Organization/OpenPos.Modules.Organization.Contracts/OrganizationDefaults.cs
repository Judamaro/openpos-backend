// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

/// <summary>Well-known values other modules may rely on.</summary>
public static class OrganizationDefaults
{
    /// <summary>Code of the main branch the wizard creates.</summary>
    public const string MainBranchCode = "MAIN";

    /// <summary>Code of the register the wizard creates.</summary>
    public const string DefaultRegisterCode = "CAJA-1";

    /// <summary>Name of the register the wizard creates.</summary>
    public const string DefaultRegisterName = "Caja 1";

    /// <summary>Ticket prefix of the register the wizard creates.</summary>
    public const string DefaultTicketPrefix = "A-";

    /// <summary>Digits of the zero-padded ticket counter.</summary>
    public const int TicketNumberDigits = 8;
}
