// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts;

/// <summary>Backup status shown on the dashboard (SEG-02 RN-6).</summary>
/// <param name="LastSuccessfulAt">When the last successful backup finished, or null when there is none.</param>
/// <param name="Overdue">True when no backup succeeded in the last 48 hours.</param>
public sealed record BackupHealth(DateTimeOffset? LastSuccessfulAt, bool Overdue);
