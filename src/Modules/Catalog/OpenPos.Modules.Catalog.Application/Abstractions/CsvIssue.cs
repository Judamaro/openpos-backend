// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>An error or a warning found in a row of an import file.</summary>
/// <param name="Row">The row number in the file.</param>
/// <param name="Column">The column the issue refers to.</param>
/// <param name="Code">The machine-readable code.</param>
/// <param name="Message">The human-readable message.</param>
/// <param name="IsWarning">True for a warning, false for an error.</param>
public sealed record CsvIssue(int Row, string Column, string Code, string Message, bool IsWarning);
