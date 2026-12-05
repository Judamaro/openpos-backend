// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>What a signed call to a plugin returned.</summary>
/// <param name="Success">Whether the plugin answered with a 2xx.</param>
/// <param name="TimedOut">Whether it did not answer within the limit.</param>
/// <param name="StatusCode">HTTP status of the answer, if there was one.</param>
/// <param name="LatencyMs">Milliseconds the call took.</param>
/// <param name="Body">The start of the answer (up to 64 KB), if any.</param>
/// <param name="Error">What went wrong.</param>
internal sealed record PluginCallOutcome(bool Success, bool TimedOut, int? StatusCode, int LatencyMs, string? Body, string? Error);

/// <summary>Makes the signed <c>POST</c> calls to a plugin (hooks and lifecycle notifications): the same <c>X-POS-*</c> headers and HMAC as a webhook, a 3 s limit, the outbound client.</summary>
/// <param name="httpClients">Creates the outbound HTTP client.</param>
/// <param name="clock">The clock.</param>
internal sealed class PluginCaller(IHttpClientFactory httpClients, IClock clock)
{
    /// <summary>Posts a JSON body to a path under the base URL of a plugin.</summary>
    /// <param name="baseUrl">The base URL of the plugin.</param>
    /// <param name="path">The path under it (<c>/pos/hooks/Diagnostics/ping</c>).</param>
    /// <param name="body">The JSON body, signed as it is.</param>
    /// <param name="secret">The signing secret of the plugin.</param>
    /// <param name="callId">Identifier of the call (event and delivery id headers).</param>
    /// <param name="callType">The <c>X-POS-Event-Type</c> of the call.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The outcome; it never throws for a plugin that is slow or down.</returns>
    public async Task<PluginCallOutcome> PostAsync(string baseUrl, string path, string body, string secret, Guid callId, string callType, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PluginLimits.HookTimeout);
        try
        {
            var timestamp = clock.UtcNow.ToUnixTimeSeconds();
            using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + path) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.TryAddWithoutValidation("X-POS-Event-Id", callId.ToString());
            request.Headers.TryAddWithoutValidation("X-POS-Event-Type", callType);
            request.Headers.TryAddWithoutValidation("X-POS-Delivery-Id", callId.ToString());
            request.Headers.TryAddWithoutValidation("X-POS-Timestamp", timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            request.Headers.TryAddWithoutValidation("X-POS-Signature", WebhookSigner.BuildHeader(secret, null, timestamp, body));

            using var client = httpClients.CreateClient(OutboundHttp.ClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var text = await ReadAsync(response, timeout.Token);
            var code = (int)response.StatusCode;
            var success = code is >= 200 and <= 299;
            return new PluginCallOutcome(success, false, code, (int)stopwatch.ElapsedMilliseconds, text, success ? null : $"HTTP {code}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new PluginCallOutcome(false, true, null, (int)stopwatch.ElapsedMilliseconds, null, $"Timeout after {PluginLimits.HookTimeout.TotalSeconds:0} s");
        }
        catch (HttpRequestException exception)
        {
            var message = exception.InnerException is { } inner && !exception.Message.StartsWith("Blocked", StringComparison.Ordinal) ? $"{exception.Message}: {inner.Message}" : exception.Message;
            return new PluginCallOutcome(false, false, null, (int)stopwatch.ElapsedMilliseconds, null, message.Length <= 500 ? message : message[..500]);
        }
        catch (IOException exception)
        {
            // The connection broke while the answer was being read.
            return new PluginCallOutcome(false, false, null, (int)stopwatch.ElapsedMilliseconds, null, exception.Message.Length <= 500 ? exception.Message : exception.Message[..500]);
        }
    }

    private static async Task<string?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[PluginLimits.MaxHookResponseBytes];
        var read = 0;
        while (read < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken);
            if (count == 0)
            {
                break;
            }

            read += count;
        }

        return read == 0 ? null : Encoding.UTF8.GetString(buffer, 0, read);
    }
}
