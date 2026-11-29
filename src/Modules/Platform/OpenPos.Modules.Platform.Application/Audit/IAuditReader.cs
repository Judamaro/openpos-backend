// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Read side of <c>platform.audit_log</c> and of the archives made after the retention window.</summary>
public interface IAuditReader
{
    /// <summary>Lists entries newest first with keyset pagination on the chain sequence.</summary>
    /// <param name="filter">The filters.</param>
    /// <param name="after">The sequence of the last entry of the previous page, or null for the first page.</param>
    /// <param name="limit">The page size.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The entries (at most <paramref name="limit"/> + 1, so the caller can tell whether another page exists).</returns>
    Task<IReadOnlyList<AuditEntryDto>> ListAsync(AuditFilter filter, long? after, int limit, CancellationToken cancellationToken);

    /// <summary>Reads up to <paramref name="max"/> matching entries, oldest first, for an export.</summary>
    /// <param name="filter">The filters.</param>
    /// <param name="max">The maximum number of entries.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<AuditEntryDto>> ListForExportAsync(AuditFilter filter, int max, CancellationToken cancellationToken);

    /// <summary>Lists the audit archives, newest range first.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The archives.</returns>
    Task<IReadOnlyList<AuditArchiveDto>> ListArchivesAsync(CancellationToken cancellationToken);

    /// <summary>Finds the asset that holds an archive.</summary>
    /// <param name="archiveId">The archive.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The asset id and a download name, or null when the archive does not exist.</returns>
    Task<(Guid AssetId, string FileName)?> FindArchiveFileAsync(Guid archiveId, CancellationToken cancellationToken);
}
