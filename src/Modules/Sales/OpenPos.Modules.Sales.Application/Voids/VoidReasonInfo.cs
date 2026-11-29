// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>An entry of the <c>void_reasons</c> catalog (POS-06).</summary>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
/// <param name="IsActive">Whether it is active.</param>
public sealed record VoidReasonInfo(string Code, string Name, bool IsActive);
