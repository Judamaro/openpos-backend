// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts;

/// <summary>Well-known keys of <c>platform.system_state</c>.</summary>
public static class SystemStateKeys
{
    /// <summary>"true" once the first-run wizard completed (CFG-01 RN-5).</summary>
    public const string SetupCompleted = "setup_completed";

    /// <summary>"true" while a restore is running (SEG-02): the API answers 503 to everything except the health checks.</summary>
    public const string MaintenanceMode = "maintenance_mode";
}
