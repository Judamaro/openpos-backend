// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts.Events;

/// <summary>The data of an export bundle of another installation was loaded into this fresh installation (<c>pos import-full</c>, OSS-05).</summary>
/// <param name="SourceCoreVersion">The core version that wrote the bundle.</param>
/// <param name="SourceGeneratedAt">When the bundle was generated.</param>
/// <param name="Tables">Tables loaded.</param>
/// <param name="Rows">Rows loaded.</param>
/// <param name="AdministratorId">The administrator created (or taken over) by the import.</param>
[IntegrationEventType("system.data_imported")]
public sealed record SystemDataImported(string SourceCoreVersion, DateTimeOffset SourceGeneratedAt, int Tables, long Rows, Guid AdministratorId) : IIntegrationEvent;
