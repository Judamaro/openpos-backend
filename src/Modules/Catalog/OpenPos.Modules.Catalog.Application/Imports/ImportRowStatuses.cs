// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Imports;

/// <summary>The row statuses of a validated import and the keyset cursor of the rows listing.</summary>
public static class ImportRowStatuses
{
    /// <summary>The row has no errors or warnings.</summary>
    public const string Valid = "VALID";

    /// <summary>The row has errors and is skipped.</summary>
    public const string Error = "ERROR";

    /// <summary>The row can be applied but has warnings.</summary>
    public const string Warning = "WARNING";

    /// <summary>Gets every status, in the order of the spec.</summary>
    public static IReadOnlyList<string> All { get; } = [Valid, Error, Warning];
}
