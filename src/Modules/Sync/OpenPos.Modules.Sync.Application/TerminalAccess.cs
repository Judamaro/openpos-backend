// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application;

/// <summary>Authentication of the endpoints that a terminal calls with its device token instead of a user session (ADR 0017, decision 6).</summary>
internal static class TerminalAccess
{
    /// <summary>Finds the active terminal of a device token.</summary>
    /// <param name="terminals">The terminal directory.</param>
    /// <param name="deviceToken">The plain token from the <c>X-Device-Token</c> header.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminal, or UNAUTHENTICATED when the token is missing, unknown or revoked.</returns>
    public static async Task<Result<TerminalInfo>> AuthenticateAsync(ITerminalDirectory terminals, string? deviceToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(deviceToken))
        {
            return SyncErrors.DeviceTokenRequired();
        }

        var terminal = await terminals.ResolveByDeviceTokenAsync(deviceToken, cancellationToken);
        return terminal is { IsActive: true } ? terminal : SyncErrors.InvalidDeviceToken();
    }
}
