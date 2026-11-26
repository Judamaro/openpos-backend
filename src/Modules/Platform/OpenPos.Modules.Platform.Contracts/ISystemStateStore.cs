// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Platform.Contracts;

/// <summary>Well-known keys of <c>platform.system_state</c>.</summary>
public static class SystemStateKeys
{
    /// <summary>"true" once the first-run wizard completed (CFG-01 RN-5).</summary>
    public const string SetupCompleted = "setup_completed";

    /// <summary>"true" while a restore is running (SEG-02, later phase).</summary>
    public const string MaintenanceMode = "maintenance_mode";
}

/// <summary>Public API of the Platform module for small system flags. Writes join the current transaction.</summary>
public interface ISystemStateStore
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);
}
