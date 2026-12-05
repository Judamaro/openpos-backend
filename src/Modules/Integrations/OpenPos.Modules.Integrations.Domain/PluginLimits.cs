// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Limits and constants of the plugins (API-03).</summary>
public static class PluginLimits
{
    /// <summary>The longest plugin id.</summary>
    public const int MaxId = 100;

    /// <summary>Where a plugin receives its events when the manifest does not say otherwise.</summary>
    public const string DefaultEventsPath = "/pos/events";

    /// <summary>Path (under the base URL) of the lifecycle notifications.</summary>
    public const string LifecyclePath = "/pos/lifecycle";

    /// <summary>Time a plugin has to answer a hook or a lifecycle notification.</summary>
    public static readonly TimeSpan HookTimeout = TimeSpan.FromSeconds(3);

    /// <summary>How long a downloaded registry index is reused.</summary>
    public static readonly TimeSpan IndexCacheDuration = TimeSpan.FromMinutes(5);

    /// <summary>Blocking hook timeouts in a row after which a plugin goes to ERROR.</summary>
    public const int ConsecutiveTimeoutsToFail = 5;

    /// <summary>The most bytes of a registry index.</summary>
    public const int MaxIndexBytes = 5 * 1024 * 1024;

    /// <summary>The most bytes of a manifest.</summary>
    public const int MaxManifestBytes = 256 * 1024;

    /// <summary>The most trusted keys of a registry source.</summary>
    public const int MaxTrustedKeys = 10;

    /// <summary>The most registry sources.</summary>
    public const int MaxSources = 20;

    /// <summary>The most bytes the response of a hook keeps.</summary>
    public const int MaxHookResponseBytes = 64 * 1024;

    /// <summary>The contract and operation of the connectivity test.</summary>
    public const string DiagnosticsContract = "Diagnostics";

    /// <summary>The operation of <see cref="DiagnosticsContract"/> that answers a ping.</summary>
    public const string PingOperation = "ping";
}
