// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Export;

/// <summary>POST /system/export-all: a ZIP with one CSV per business entity, a manifest, the schema and the assets, built by the export worker (OSS-05). The optional password encrypts the ZIP with AES-256-GCM.</summary>
/// <param name="Password">The password that protects the file, or null for a plain ZIP.</param>
[Audited(PermissionCodes.SystemDataExportAll)]
public sealed record ExportAllCommand(string? Password) : ICommand<ExportAllAcceptedDto>;
