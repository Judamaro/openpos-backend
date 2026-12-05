// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>
/// Reads the registry indexes and the manifests through the outbound client (no redirects, SSRF checked when connecting). An index is kept for five
/// minutes per source and URL; a manifest is never cached because its exact bytes are what the signature covers.
/// </summary>
/// <param name="httpClients">Creates the outbound HTTP client.</param>
/// <param name="clock">The clock.</param>
internal sealed class PluginRegistryClient(IHttpClientFactory httpClients, IClock clock) : IPluginRegistryClient
{
    private readonly ConcurrentDictionary<(Guid Source, string Url), (DateTimeOffset ExpiresAt, IReadOnlyList<RegistryPlugin> Plugins)> _cache = new();

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RegistryPlugin>>> GetIndexAsync(PluginRegistrySource source, CancellationToken cancellationToken)
    {
        var key = (source.Id, source.Url);
        if (_cache.TryGetValue(key, out var cached) && cached.ExpiresAt > clock.UtcNow)
        {
            return Result<IReadOnlyList<RegistryPlugin>>.Success(cached.Plugins);
        }

        var downloaded = await DownloadAsync(source.Url, PluginLimits.MaxIndexBytes, cancellationToken);
        if (downloaded.IsFailure)
        {
            return downloaded.Error;
        }

        var parsed = ParseIndex(downloaded.Value, new Uri(source.Url));
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        _cache[key] = (clock.UtcNow + PluginLimits.IndexCacheDuration, parsed.Value);
        return parsed;
    }

    /// <inheritdoc />
    public Task<Result<byte[]>> DownloadManifestAsync(string url, CancellationToken cancellationToken) =>
        DownloadAsync(url, PluginLimits.MaxManifestBytes, cancellationToken);

    private static Result<IReadOnlyList<RegistryPlugin>> ParseIndex(byte[] bytes, Uri indexUri)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var plugins = new List<RegistryPlugin>();
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("plugins", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return PluginErrors.RegistryUnavailable("The registry index has no 'plugins' list");
            }

            foreach (var item in list.EnumerateArray())
            {
                var id = Text(item, "id");
                if (id is null || !item.TryGetProperty("versions", out var versions) || versions.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var offered = new List<RegistryVersion>();
                foreach (var version in versions.EnumerateArray())
                {
                    var number = Text(version, "version");
                    var manifestUrl = Text(version, "manifest_url");
                    var signature = Text(version, "signature");
                    if (number is null || manifestUrl is null || signature is null || !Uri.TryCreate(indexUri, manifestUrl, out var absolute))
                    {
                        continue;
                    }

                    offered.Add(new RegistryVersion(number, Text(version, "core_compat") ?? string.Empty, absolute.ToString(), signature));
                }

                plugins.Add(new RegistryPlugin(id, Text(item, "name") ?? id, Text(item, "description"), offered));
            }

            return Result<IReadOnlyList<RegistryPlugin>>.Success(plugins);
        }
        catch (JsonException)
        {
            return PluginErrors.RegistryUnavailable("The registry index is not valid JSON");
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString() : null;

    private async Task<Result<byte[]>> DownloadAsync(string url, int maxBytes, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(WebhookLimits.RequestTimeout);
        try
        {
            using var client = httpClients.CreateClient(OutboundHttp.ClientName);
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return PluginErrors.RegistryUnavailable($"{url} answered HTTP {(int)response.StatusCode}");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > maxBytes)
                {
                    return PluginErrors.RegistryUnavailable($"{url} is larger than {maxBytes} bytes");
                }
            }

            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PluginErrors.RegistryUnavailable($"{url} did not answer in time");
        }
        catch (HttpRequestException exception)
        {
            return PluginErrors.RegistryUnavailable($"{url} could not be reached: {exception.Message}");
        }
    }
}
