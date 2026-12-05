// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Samples.HelloPlugin;

/// <summary>A request the plugin accepted: what the core sent and the headers that identify it.</summary>
/// <param name="Kind">What it was: <c>event</c>, <c>hook</c> or <c>lifecycle</c>.</param>
/// <param name="Type">The event type, the hook (<c>Diagnostics.ping</c>) or the lifecycle event (<c>installed</c>).</param>
/// <param name="Id">The <c>X-POS-Event-Id</c> of the request.</param>
/// <param name="Body">The exact request body.</param>
public sealed record ReceivedRequest(string Kind, string Type, string Id, string Body);

/// <summary>The state of the sample: the secret it verifies with, what it received and how long it takes to answer a ping. Thread-safe.</summary>
public sealed class HelloPluginState
{
    private readonly List<ReceivedRequest> _received = [];

    /// <summary>Gets or sets the signing secret the core gave at install (<c>whsec_...</c>). Requests are rejected with 401 until it is set.</summary>
    public string? SigningSecret { get; set; }

    /// <summary>Gets or sets an artificial delay before the ping answers, to try the 3 s limit of the core.</summary>
    public TimeSpan PingDelay { get; set; } = TimeSpan.Zero;

    /// <summary>Gets or sets how far a request timestamp may be from now, to refuse replays.</summary>
    public TimeSpan TimestampTolerance { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Gets or sets whether <c>GET /pos/received</c> is mapped. It has no authentication and returns the received payloads, so it is off by default.</summary>
    public bool ExposeReceived { get; set; }

    /// <summary>Gets a snapshot of the accepted requests, oldest first.</summary>
    public IReadOnlyList<ReceivedRequest> Received
    {
        get
        {
            lock (_received)
            {
                return [.. _received];
            }
        }
    }

    /// <summary>Records an accepted request.</summary>
    /// <param name="request">The request.</param>
    public void Record(ReceivedRequest request)
    {
        lock (_received)
        {
            _received.Add(request);
        }
    }
}
