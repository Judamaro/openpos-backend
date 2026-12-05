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
        Assert.Equal("42", EntityKeys.Derive("purchase_order.approved", "{\"order_id\":42}", EventId));
    }

    [Theory]
    [InlineData("purchase_order.approved", "order_id")]
    [InlineData("purchase_order.closed", "order_id")]
    [InlineData("cash_session.opened", "session_id")]
    [InlineData("cash_session.closed", "session_id")]
    [InlineData("cash_session.difference_detected", "session_id")]
    [InlineData("modifier_group.updated", "group_id")]
    [InlineData("stock.count_posted", "count_id")]
    [InlineData("stock.transfer_dispatched", "transfer_id")]
    [InlineData("stock.transfer_received", "transfer_id")]
    [InlineData("stock.transfer_discrepancy", "transfer_id")]
    [InlineData("stock.adjusted", "adjustment_id")]
    [InlineData("stock.movement_recorded", "movement_id")]
    [InlineData("cash.movement_recorded", "movement_id")]
    [InlineData("price.changed", "variant_id")]
    [InlineData("tax.rate_updated", "rate_id")]
    [InlineData("tax.profile_updated", "profile_id")]
    [InlineData("purchase_receipt.posted", "receipt_id")]
    [InlineData("import.completed", "job_id")]
    [InlineData("export.completed", "job_id")]
    [InlineData("loyalty.points_earned", "customer_id")]
    [InlineData("receipt.printed", "sale_id")]
    [InlineData("auth.login_failed", "user_id")]
    public void Derive_UsesTheExplicitMappingWhenThePropertyDiffersFromThePrefix(string eventType, string property)
    {
        Assert.Equal("key-1", EntityKeys.Derive(eventType, "{\"" + property + "\":\"key-1\"}", EventId));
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
