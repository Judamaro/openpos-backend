// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>
/// Placeholder <see cref="ISetupStatusProvider"/> reading the <c>setup_completed</c> flag of <c>platform.system_state</c>.
/// The Organization module (F1) writes the flag when the wizard completes and may replace this provider.
/// </summary>
/// <param name="dataSource">The data source used to read the flag outside any request transaction.</param>
internal sealed class SystemStateSetupStatusProvider(NpgsqlDataSource dataSource) : ISetupStatusProvider
{
    /// <inheritdoc />
    public async Task<bool> IsSetupCompletedAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT value FROM platform.system_state WHERE key = @key");
        command.Parameters.AddWithValue("key", SystemStateKeys.SetupCompleted);
        var value = await command.ExecuteScalarAsync(cancellationToken) as string;

        return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }
}
