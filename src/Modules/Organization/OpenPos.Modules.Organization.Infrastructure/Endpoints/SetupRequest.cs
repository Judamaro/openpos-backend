// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Body of POST /setup.</summary>
/// <param name="Business">Business data.</param>
/// <param name="Admin">Administrator account.</param>
/// <param name="Branch">Optional main branch data.</param>
/// <param name="Register">Optional first register data.</param>
public sealed record SetupRequest(SetupBusinessInput Business, SetupAdminInput Admin, SetupBranchInput? Branch, SetupRegisterInput? Register);
