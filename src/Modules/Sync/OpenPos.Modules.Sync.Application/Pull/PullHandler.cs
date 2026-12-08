// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Pull;

/// <summary>Pulls what changed on the server since a cursor (OFF-02 RN-12).</summary>
/// <param name="DeviceToken">The device token of the terminal.</param>
/// <param name="Since">The opaque cursor of the last pull, or null for the first one.</param>
public sealed record PullQuery(string? DeviceToken, string? Since) : IQuery<PullResponse>;

/// <summary>Response of <c>GET /sync/pull</c>.</summary>
/// <param name="Catalog">The page of the catalog snapshot.</param>
/// <param name="Customers">The customers changed since the cursor.</param>
/// <param name="BundleChanged">Whether users, permissions, PINs, methods or settings changed: the terminal should ask for the bundle again.</param>
/// <param name="NextCursor">The cursor to send in the next pull.</param>
/// <param name="HasMore">Whether another pull with <paramref name="NextCursor"/> has more to return.</param>
public sealed record PullResponse(PullCatalog Catalog, IReadOnlyList<SyncCustomer> Customers, bool BundleChanged, string NextCursor, bool HasMore);

/// <summary>The page of the catalog snapshot of a pull.</summary>
/// <param name="Changed">The variants created or changed.</param>
/// <param name="Deleted">The variants deleted.</param>
/// <param name="CatalogVersion">The version of the catalog at the end of the page.</param>
public sealed record PullCatalog(IReadOnlyList<object> Changed, IReadOnlyList<Guid> Deleted, string? CatalogVersion);

/// <summary>The position of a terminal: where its catalog and its customers stand, and the fingerprint of the bundle it holds.</summary>
/// <param name="Catalog">The catalog cursor.</param>
/// <param name="CustomersAt">The change instant of the last customer received.</param>
/// <param name="CustomersAfter">The id of the last customer received.</param>
/// <param name="Bundle">The fingerprint of the bundle content at the last pull.</param>
internal sealed record PullCursor(string? Catalog, DateTimeOffset? CustomersAt, Guid? CustomersAfter, string? Bundle)
{
    /// <summary>Encodes the cursor as opaque base64url JSON.</summary>
    /// <returns>The cursor.</returns>
    public string Encode() => Base64Url(JsonSerializer.SerializeToUtf8Bytes(this, SyncJson.Options));

    /// <summary>Decodes a cursor.</summary>
    /// <param name="text">The cursor text; null or empty means the beginning.</param>
    /// <param name="cursor">The cursor when valid.</param>
    /// <returns>True when the text is a cursor this server issued (or empty).</returns>
    public static bool TryDecode(string? text, out PullCursor cursor)
    {
        cursor = new PullCursor(null, null, null, null);
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        try
        {
            var padded = text.Replace('-', '+').Replace('_', '/');
            padded = padded.PadRight(padded.Length + ((4 - (padded.Length % 4)) % 4), '=');
            cursor = JsonSerializer.Deserialize<PullCursor>(Convert.FromBase64String(padded), SyncJson.Options) ?? cursor;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return false;
        }
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// Handler of <see cref="PullQuery"/>: the catalog first, then the customers; the bundle fingerprint rides in the cursor. Neither feed returns rows changed
/// stamped at or after the commit-safe watermark (<see cref="IPullWatermark"/>), so a cursor never moves past a row that a transaction in flight may still commit.
/// </summary>
internal sealed class PullHandler(
    ITerminalDirectory terminals,
    ICatalogSnapshotReader catalog,
    ICustomerChangeFeed customerFeed,
    IBusinessSettingsReader businessSettings,
    IPaymentMethodCatalog paymentMethods,
    IOfflineUserDirectory offlineUsers,
    IPullWatermark watermark) : IQueryHandler<PullQuery, PullResponse>
{
    private const int PageSize = 200;

    /// <inheritdoc />
    public async Task<Result<PullResponse>> Handle(PullQuery query, CancellationToken cancellationToken)
    {
        var terminal = await TerminalAccess.AuthenticateAsync(terminals, query.DeviceToken, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        if (!PullCursor.TryDecode(query.Since, out var cursor))
        {
            return SyncErrors.InvalidCursor();
        }

        var fingerprint = await BundleFingerprintAsync(terminal.Value, cancellationToken);
        var bundleChanged = cursor.Bundle != fingerprint;

        // Rows stamped at or after the watermark may belong to a transaction that has not committed yet: they come on a later pull, so a cursor never moves past one.
        var upTo = await watermark.GetAsync(cancellationToken);
        var page = await catalog.GetPageAsync(cursor.Catalog, PageSize, upTo, cancellationToken);
        if (page.IsFailure)
        {
            return page.Error;
        }

        if (page.Value.HasMore)
        {
            return new PullResponse(
                new PullCatalog(page.Value.Changed, page.Value.Deleted, page.Value.CatalogVersion),
                [],
                bundleChanged,
                (cursor with { Catalog = page.Value.NextCursor, Bundle = fingerprint }).Encode(),
                true);
        }

        var customers = await customerFeed.ListChangedAsync(cursor.CustomersAt, cursor.CustomersAfter, PageSize, upTo, cancellationToken);
        var last = customers.Customers.Count > 0 ? customers.Customers[^1] : null;
        var next = new PullCursor(page.Value.NextCursor ?? cursor.Catalog, last?.UpdatedAt ?? cursor.CustomersAt, last?.Id ?? cursor.CustomersAfter, fingerprint);
        return new PullResponse(new PullCatalog(page.Value.Changed, page.Value.Deleted, page.Value.CatalogVersion), customers.Customers, bundleChanged, next.Encode(), customers.HasMore);
    }

    /// <summary>A hash of what the bundle carries for the terminal (without its issue and expiry instants): it changes when users, permissions, PINs, methods or settings do.</summary>
    private async Task<string> BundleFingerprintAsync(TerminalInfo terminal, CancellationToken cancellationToken)
    {
        var business = await businessSettings.GetAsync(cancellationToken);
        if (business is null)
        {
            return "no-setup";
        }

        var methods = await paymentMethods.ListActiveAsync(terminal.BranchId, cancellationToken);
        var users = await offlineUsers.ListAsync(terminal.BranchId, IssueOfflineBundleCommandHandler.EligiblePermissions, cancellationToken);
        var content = OfflineBundleBuilder.Build(terminal, business, methods, users, null, DateTimeOffset.UnixEpoch);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));
    }
}
