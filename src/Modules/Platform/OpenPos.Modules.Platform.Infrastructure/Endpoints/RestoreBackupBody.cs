// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Endpoints;

/// <summary>Body of <c>POST /backups/{id}/restore</c>.</summary>
/// <param name="Password">The current password of the administrator.</param>
/// <param name="Confirmation">The confirmation phrase <c>RESTAURAR</c>.</param>
internal sealed record RestoreBackupBody(string Password, string Confirmation);
