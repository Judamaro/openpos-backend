// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>
/// Filesystem <see cref="IAssetStore"/>: bytes under <c>{Assets:Path}/{sha[0..2]}/{id}</c>, registry row in <c>platform.assets</c> on the
/// shared session. The file is written before the row, so a rolled-back transaction can leave an orphan file (never an orphan row).
/// </summary>
/// <param name="session">The shared database session that holds the registry row.</param>
/// <param name="clock">The clock that stamps the creation moment.</param>
/// <param name="options">The options with the root folder of the store.</param>
internal sealed class FileSystemAssetStore(IDbSession session, IClock clock, IOptions<AssetStoreOptions> options) : IAssetStore
{
    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="contentType" /> is null, empty or whitespace.</exception>
    public async Task<StoredAsset> SaveAsync(ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        var id = Guid.CreateVersion7();
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(content.Span));
        var relative = System.IO.Path.Combine(sha256[..2], id.ToString("N"));
        var full = FullPath(relative);

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, content.ToArray(), cancellationToken);

        var createdAt = clock.UtcNow;
        await session.ExecuteAsync(
            """
            INSERT INTO platform.assets (id, content_type, size, sha256, path, created_at)
            VALUES (@id, @contentType, @size, @sha256, @path, @createdAt)
            """,
            new { id, contentType, size = (long)content.Length, sha256, path = relative, createdAt = createdAt.UtcDateTime },
            cancellationToken);

        return new StoredAsset(id, contentType, content.Length, sha256, createdAt);
    }

    /// <inheritdoc />
    public async Task<AssetContent?> OpenAsync(Guid id, CancellationToken cancellationToken = default)
    {
        AssetRow? row = await Find(id, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var full = FullPath(row.Path);
        if (!File.Exists(full))
        {
            return null;
        }

        return new AssetContent(ToInfo(row), new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true));
    }

    /// <inheritdoc />
    public async Task<StoredAsset?> GetInfoAsync(Guid id, CancellationToken cancellationToken = default) =>
        await Find(id, cancellationToken) is { } row ? ToInfo(row) : null;

    /// <inheritdoc />
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        AssetRow? row = await Find(id, cancellationToken);
        if (row is null)
        {
            return;
        }

        await session.ExecuteAsync("DELETE FROM platform.assets WHERE id = @id", new { id }, cancellationToken);
        var full = FullPath(row.Path);
        if (File.Exists(full))
        {
            File.Delete(full);
        }
    }

    private Task<AssetRow?> Find(Guid id, CancellationToken cancellationToken) =>
        session.QuerySingleOrDefaultAsync<AssetRow>(
            "SELECT id AS Id, content_type AS ContentType, size AS Size, sha256 AS Sha256, path AS Path, created_at AS CreatedAt FROM platform.assets WHERE id = @id",
            new { id },
            cancellationToken);

    private string FullPath(string relative)
    {
        var root = System.IO.Path.GetFullPath(options.Value.Path);
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, relative));
        if (!full.StartsWith(root, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Asset path escapes the store root.");
        }

        return full;
    }

    private static StoredAsset ToInfo(AssetRow row) => new(row.Id, row.ContentType, row.Size, row.Sha256, new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc)));

    private sealed record AssetRow(Guid Id, string ContentType, long Size, string Sha256, string Path, DateTime CreatedAt);
}
