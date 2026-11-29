// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>The values of <c>sales.print_status</c> (TIC-01 RN-5): the print outcome never changes the state of the sale.</summary>
public static class PrintStatuses
{
    /// <summary>Nothing was reported yet.</summary>
    public const string None = "NONE";

    /// <summary>The client printed the receipt.</summary>
    public const string Printed = "PRINTED";

    /// <summary>The client could not print the receipt.</summary>
    public const string Failed = "FAILED";

    /// <summary>Whether <paramref name="status"/> is a value a client may report.</summary>
    /// <param name="status">The status.</param>
    /// <returns>True for PRINTED and FAILED.</returns>
    public static bool IsReportable(string? status) => status is Printed or Failed;
}
