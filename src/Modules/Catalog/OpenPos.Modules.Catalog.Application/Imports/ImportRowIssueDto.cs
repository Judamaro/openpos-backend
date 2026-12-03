// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Imports;

/// <summary>An error or warning attached to a validated row.</summary>
/// <param name="Column">The column the issue refers to.</param>
/// <param name="Code">The machine-readable code (MISSING_REQUIRED, SKU_EXISTS...).</param>
/// <param name="Message">The human-readable message.</param>
/// <param name="Severity">ERROR or WARNING.</param>
public sealed record ImportRowIssueDto(string Column, string Code, string Message, string Severity);
