// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Row of <c>platform.system_state</c>: small key/value flags such as <c>setup_completed</c>.</summary>
public sealed class SystemStateEntry
{
    /// <summary>Gets or sets the key of the flag.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the value of the flag.</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>Gets or sets the moment the flag was last written.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
