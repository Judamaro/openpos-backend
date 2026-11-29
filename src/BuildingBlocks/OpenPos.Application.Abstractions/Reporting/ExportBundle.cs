// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>The file built for an <see cref="IExportBundleDefinition"/>.</summary>
/// <param name="File">The file.</param>
/// <param name="RecordCount">How many records (rows over every entity) the file holds.</param>
public sealed record ExportBundle(ExportedFile File, int RecordCount);
