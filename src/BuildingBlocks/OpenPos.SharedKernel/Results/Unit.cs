// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Results;

/// <summary>Result payload of commands without a response body.</summary>
public readonly record struct Unit
{
    /// <summary>Gets the single <see cref="Unit"/> value.</summary>
    public static Unit Value => default;
}
