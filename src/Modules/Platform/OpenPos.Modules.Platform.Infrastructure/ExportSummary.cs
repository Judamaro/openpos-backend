// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>What <c>pos export-all</c> reports.</summary>
/// <param name="Records">Rows exported over every entity.</param>
/// <param name="Bytes">Size of the file.</param>
/// <param name="Encrypted">Whether the file is encrypted with the given password.</param>
public sealed record ExportSummary(int Records, long Bytes, bool Encrypted);
