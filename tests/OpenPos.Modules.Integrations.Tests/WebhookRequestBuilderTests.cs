// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class WebhookRequestBuilderTests
{
    [Fact]
    public void BuildBody_ProducesTheEnvelopeWithTheReferenceShape()
    {
        var body = WebhookRequestBuilder.BuildBody(
            Guid.Parse("0190a1b2-0000-7000-8000-000000000001"),
            "sale.completed",
            DateTimeOffset.FromUnixTimeSeconds(1700000000),
            null,
            null,
            1,
            "{\"sale_id\":\"s-1\",\"total\":\"12500.0000\"}");

        Assert.Equal(WebhookSignerTests.ReferenceBody, body);
    }

    [Fact]
    public void BuildBody_WithBranchAndActor_WritesThemAsStrings()
    {
        var branch = Guid.CreateVersion7();
        var actor = Guid.CreateVersion7();

        var body = WebhookRequestBuilder.BuildBody(Guid.CreateVersion7(), "x.y", DateTimeOffset.UtcNow, branch, actor, 2, "{}");
        using var document = JsonDocument.Parse(body);

        Assert.Equal(branch.ToString(), document.RootElement.GetProperty("branch_id").GetString());
        Assert.Equal(actor.ToString(), document.RootElement.GetProperty("actor_id").GetString());
        Assert.Equal(2, document.RootElement.GetProperty("schema_version").GetInt32());
    }
}
