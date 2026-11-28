// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>State of a cash session as the other modules see it.</summary>
public enum CashSessionState
{
    /// <summary>The session accepts sales.</summary>
    Open,

    /// <summary>The cashier is counting; new sales are rejected.</summary>
    Closing,

    /// <summary>The session is closed.</summary>
    Closed,
}
