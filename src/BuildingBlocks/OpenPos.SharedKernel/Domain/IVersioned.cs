// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Anything exposing an optimistic-concurrency version (rendered as the <c>ETag</c> header).</summary>
public interface IVersioned
{
    /// <summary>Gets the optimistic-concurrency version.</summary>
    int Version { get; }
}
