// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class EntityKeysTests
{
    private static readonly Guid EventId = Guid.Parse("0190a1b2-0000-7000-8000-000000000009");

    [Fact]
    public void Derive_UsesThePrefixIdPropertyOfThePayload()
    {
        Assert.Equal("abc-1", EntityKeys.Derive("sale.completed", "{\"sale_id\":\"abc-1\",\"total\":\"1\"}", EventId));
        Assert.Equal("cus-7", EntityKeys.Derive("customer.updated", "{\"customer_id\":\"cus-7\"}", EventId));
    }

    [Fact]
    public void Derive_WithANumericId_UsesItsText()
    {
        Assert.Equal("42", EntityKeys.Derive("purchase_order.approved", "{\"purchase_order_id\":42}", EventId));
    }

    [Theory]
    [InlineData("{\"order_id\":\"x\"}")]
    [InlineData("{\"sale_id\":null}")]
    [InlineData("{\"sale_id\":\"\"}")]
    [InlineData("{\"sale_id\":{\"a\":1}}")]
    [InlineData("[1,2]")]
    [InlineData("not json")]
    public void Derive_WithoutAUsableProperty_FallsBackToTheEventId(string payload)
    {
        Assert.Equal(EventId.ToString(), EntityKeys.Derive("sale.completed", payload, EventId));
    }

    [Fact]
    public void Derive_WithATypeWithoutDot_UsesTheWholeTypeAsPrefix()
    {
        Assert.Equal("w-1", EntityKeys.Derive("ping", "{\"ping_id\":\"w-1\"}", EventId));
    }
}
