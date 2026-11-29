// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Time;

/// <summary>Source of the current UTC time; injectable for deterministic tests.</summary>
public interface IClock
{
    /// <summary>Gets the current instant in UTC.</summary>
    DateTimeOffset UtcNow { get; }
}
