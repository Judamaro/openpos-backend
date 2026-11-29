// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Setup;

/// <summary>Gets the setup status.</summary>
public sealed record GetSetupStatusQuery : IQuery<SetupStatusDto>;

/// <summary>
/// First-run wizard (CFG-01): in ONE transaction creates the business settings, the administrator (through the Identity contract), the
/// main branch, register "Caja 1" and a default terminal, then raises the setup flag that opens the SetupGate. Any failure rolls it all back.
/// </summary>
/// <param name="Business">Business data.</param>
/// <param name="Admin">Administrator account.</param>
/// <param name="Branch">Optional main branch data.</param>
/// <param name="Register">Optional first register data.</param>
public sealed record CompleteSetupCommand(SetupBusinessInput Business, SetupAdminInput Admin, SetupBranchInput? Branch, SetupRegisterInput? Register)
    : ICommand<SetupResultDto>;
