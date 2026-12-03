// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>What <c>pos import-full</c> reports.</summary>
/// <param name="SourceCoreVersion">The core version that wrote the bundle.</param>
/// <param name="SourceGeneratedAt">When the bundle was generated.</param>
/// <param name="Tables">Tables loaded.</param>
/// <param name="Rows">Rows loaded.</param>
/// <param name="AssetFiles">Asset files written.</param>
/// <param name="AdministratorId">The administrator created or taken over.</param>
/// <param name="AdministratorUsername">The username of that administrator.</param>
public sealed record ImportFullSummary(string SourceCoreVersion, DateTimeOffset SourceGeneratedAt, int Tables, long Rows, int AssetFiles, Guid AdministratorId, string AdministratorUsername);
