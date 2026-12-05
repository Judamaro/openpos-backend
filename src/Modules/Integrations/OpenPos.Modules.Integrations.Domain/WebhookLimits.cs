// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Limits and constants of the webhooks (API-02).</summary>
public static class WebhookLimits
{
    /// <summary>The longest URL.</summary>
    public const int MaxUrl = 2048;

    /// <summary>The longest description.</summary>
    public const int MaxDescription = 200;

    /// <summary>The most event types a subscription can name.</summary>
    public const int MaxEventTypes = 100;

    /// <summary>The longest event type (or pattern).</summary>
    public const int MaxEventType = 100;

    /// <summary>The most subscriptions an installation can have.</summary>
    public const int MaxSubscriptions = 50;

    /// <summary>Consecutive failed attempts after which a subscription is suspended.</summary>
    public const int SuspendAfterFailures = 50;

    /// <summary>How long the previous secret keeps signing after a rotation.</summary>
    public static readonly TimeSpan SecretRotationOverlap = TimeSpan.FromHours(24);

    /// <summary>Time an endpoint has to answer.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How long a worker owns a claimed delivery before another one may take it.</summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(30);

    /// <summary>Bytes of the response body kept in an attempt.</summary>
    public const int ResponseExcerptBytes = 1024;

    /// <summary>Days terminal deliveries are kept.</summary>
    public const int RetentionDays = 30;

    /// <summary>The synthetic event type of the test deliveries.</summary>
    public const string PingType = "ping";
}
