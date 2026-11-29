// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Status of a cash session.</summary>
public enum SessionStatus
{
    /// <summary>The session accepts sales and movements.</summary>
    Open,

    /// <summary>The cashier is counting; new sales are rejected.</summary>
    Closing,

    /// <summary>The session is closed and immutable.</summary>
    Closed,
}
