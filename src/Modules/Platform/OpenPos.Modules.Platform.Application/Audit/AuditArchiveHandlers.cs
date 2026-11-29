// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Handlers of the audit archive endpoints: listing and downloading (the download is itself audited, SEG-01 RN-6).</summary>
/// <param name="reader">The audit reader.</param>
/// <param name="assets">The asset store.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class AuditArchiveHandlers(IAuditReader reader, IAssetStore assets, IAuditLog audit) :
    IQueryHandler<ListAuditArchivesQuery, IReadOnlyList<AuditArchiveDto>>,
    IQueryHandler<DownloadAuditArchiveQuery, AuditArchiveFile>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AuditArchiveDto>>> Handle(ListAuditArchivesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<AuditArchiveDto>>.Success(await reader.ListArchivesAsync(cancellationToken));

    /// <inheritdoc />
    public async Task<Result<AuditArchiveFile>> Handle(DownloadAuditArchiveQuery query, CancellationToken cancellationToken)
    {
        var file = await reader.FindArchiveFileAsync(query.ArchiveId, cancellationToken);
        if (file is null || await assets.OpenAsync(file.Value.AssetId, cancellationToken) is not { } content)
        {
            return PlatformErrors.AuditArchiveNotFound();
        }

        await audit.RecordAsync(new AuditEntry("audit.archive.downloaded", "audit_archive", query.ArchiveId.ToString()), cancellationToken);
        return new AuditArchiveFile(content, file.Value.FileName);
    }
}
