// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>
/// Decides whether the target of <c>pos import-full</c> is a fresh installation: the first-run wizard has not completed (<c>setup_completed</c> of
/// <c>platform.system_state</c> is not <c>true</c>) and the business holds no products, no sales and no customers other than the system customer
/// that every installation seeds. Seeded reference data (permissions, roles, currencies, payment methods, ...) does not count.
/// </summary>
internal static class FreshInstallCheck
{
    /// <summary>Lists what makes the installation non-fresh.</summary>
    /// <param name="connection">An open connection to the target database.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The reasons; empty when the installation is fresh.</returns>
    public static async Task<IReadOnlyList<string>> FindReasonsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT COALESCE((SELECT value FROM platform.system_state WHERE key = @setup), '') = 'true',
                   EXISTS (SELECT 1 FROM catalog.products),
                   EXISTS (SELECT 1 FROM sales.sales),
                   EXISTS (SELECT 1 FROM customers.customers WHERE NOT is_system)
            """,
            connection);
        command.Parameters.AddWithValue("setup", SystemStateKeys.SetupCompleted);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var reasons = new List<string>();
        string[] names = ["the first-run setup is already completed", "there are products", "there are sales", "there are customers"];
        for (var index = 0; index < names.Length; index++)
        {
            if (reader.GetBoolean(index))
            {
                reasons.Add(names[index]);
            }
        }

        return reasons;
    }
}
