// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Persistence of supervisor override tokens.</summary>
public interface IOverrideTokenRepository
{
    /// <summary>Starts tracking a new token.</summary>
    /// <param name="token">The token to add.</param>
    void Add(OverrideToken token);
}
