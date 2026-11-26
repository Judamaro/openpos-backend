// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Persistence;

/// <summary>Applies the migrations of one module. All migrators run at startup, in <see cref="Order"/>, under a pg advisory lock.</summary>
public interface IModuleMigrator
{
    string Module { get; }

    /// <summary>Lower runs first. Platform is 0; business modules use 100 and above.</summary>
    int Order { get; }

    Task MigrateAsync(string connectionString, CancellationToken cancellationToken);

    Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken);
}
