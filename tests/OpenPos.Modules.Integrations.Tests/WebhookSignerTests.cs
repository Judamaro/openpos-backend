// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class WebhookSignerTests
{
    // The reference example of the documentation (README, "Webhooks"): keep these values in sync with it.
    public const string ReferenceSecret = "whsec_test_secret";
    public const long ReferenceTimestamp = 1700000000;
    public const string ReferenceBody = "{\"id\":\"0190a1b2-0000-7000-8000-000000000001\",\"type\":\"sale.completed\",\"occurred_at\":\"2023-11-14T22:13:20.0000000Z\",\"branch_id\":null,\"actor_id\":null,\"schema_version\":1,\"payload\":{\"sale_id\":\"s-1\",\"total\":\"12500.0000\"}}";
    public const string ReferenceSignature = "a5c3307227bab15418853a7758e544f3600a68efe45f1f8a3b9c56d743870eb0";
    public const string ReferencePreviousSecret = "whsec_previous_secret";
    public const string ReferencePreviousSignature = "116ae8b33c01bf49755b281eb0718857cefbc78369b890452e6541779e92b5ae";

    [Fact]
    public void Sign_ReferenceExample_MatchesTheDocumentedSignature()
    {
        Assert.Equal(ReferenceSignature, WebhookSigner.Sign(ReferenceSecret, ReferenceTimestamp, ReferenceBody));
    }

    [Fact]
    public void BuildHeader_WithoutPreviousSecret_HasOneSignature()
    {
        Assert.Equal("v1=" + ReferenceSignature, WebhookSigner.BuildHeader(ReferenceSecret, null, ReferenceTimestamp, ReferenceBody));
    }

    [Fact]
    public void BuildHeader_DuringRotation_HasBothSignaturesCurrentFirst()
    {
        var header = WebhookSigner.BuildHeader(ReferenceSecret, ReferencePreviousSecret, ReferenceTimestamp, ReferenceBody);

        Assert.Equal($"v1={ReferenceSignature},v1={ReferencePreviousSignature}", header);
    }

    [Fact]
    public void Sign_ChangedBodyOrTimestamp_ChangesTheSignature()
    {
        Assert.NotEqual(ReferenceSignature, WebhookSigner.Sign(ReferenceSecret, ReferenceTimestamp, ReferenceBody + " "));
        Assert.NotEqual(ReferenceSignature, WebhookSigner.Sign(ReferenceSecret, ReferenceTimestamp + 1, ReferenceBody));
    }

    [Fact]
    public void GenerateSecret_HasThePrefixAnd32RandomBytesInBase64Url()
    {
        var secret = WebhookSigner.GenerateSecret();

        Assert.StartsWith("whsec_", secret);
        Assert.Equal(43, secret.Length - "whsec_".Length);
        Assert.DoesNotContain('+', secret);
        Assert.DoesNotContain('/', secret);
        Assert.NotEqual(secret, WebhookSigner.GenerateSecret());
    }
}
