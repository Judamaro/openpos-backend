// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the loyalty and coupon tests (CLI-03): the program, the customers' points, the coupons and the discounts of a sale.</summary>
public abstract class MarketingTestBase(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    protected async Task EnableLoyaltyAsync(HttpClient admin, string perPoint = "1000.0000", string pointValue = "10.0000", int minimum = 0) =>
        await OkAsync(await SendAsync(admin, HttpMethod.Patch, "/api/v1/settings/loyalty", new { enabled = true, amount_per_point = perPoint, point_value = pointValue, min_points_to_redeem = minimum }));

    protected async Task<Guid> NewCustomerAsync(HttpClient admin, string name = "Ana Perez") =>
        IdOf(await CreatedAsync(admin, "/api/v1/customers", new { full_name = name, type = "PERSON" }));

    protected async Task GrantPointsAsync(HttpClient admin, Guid customerId, int points) =>
        await OkAsync(await PostAsync(admin, $"/api/v1/customers/{customerId}/loyalty/adjustments", new { points, reason = "Puntos iniciales" }), HttpStatusCode.Created);

    protected async Task<int> PointsAsync(HttpClient client, Guid customerId) =>
        (await GetOkAsync(client, $"/api/v1/customers/{customerId}/loyalty"))["balance"]!.GetValue<int>();

    protected async Task<JsonNode> SaleForAsync(HttpClient client, Product product, Guid? customerId, string quantity = "1")
    {
        var sale = await NewSaleAsync(client, extra: customerId is null ? new { } : new { customer_id = customerId });
        return await AddAsync(client, sale, product, quantity);
    }

    protected Task<HttpResponseMessage> TryRedeemAsync(HttpClient client, JsonNode sale, int points) =>
        SendVersionedAsync(client, HttpMethod.Put, $"/api/v1/sales/{IdOf(sale)}/loyalty", VersionOf(sale), new { points });

    protected async Task<JsonNode> RedeemAsync(HttpClient client, JsonNode sale, int points) => await OkAsync(await TryRedeemAsync(client, sale, points));

    protected Task<HttpResponseMessage> TryCouponAsync(HttpClient client, JsonNode sale, string code) =>
        SendVersionedAsync(client, HttpMethod.Put, $"/api/v1/sales/{IdOf(sale)}/coupon", VersionOf(sale), new { code });

    protected async Task<JsonNode> CouponAsync(HttpClient client, JsonNode sale, string code) => await OkAsync(await TryCouponAsync(client, sale, code));

    protected async Task<JsonNode> CreateCouponAsync(HttpClient admin, string code, string type = "PERCENT", string value = "10", object? extra = null)
    {
        var body = new Dictionary<string, object?> { ["code"] = code, ["type"] = type, ["value"] = value };
        foreach (var property in JsonSerializer.SerializeToNode(extra ?? new { }, Json)!.AsObject())
        {
            body[property.Key] = property.Value?.DeepClone();
        }

        return await OkAsync(await PostAsync(admin, "/api/v1/coupons", body), HttpStatusCode.Created);
    }

    protected async Task<JsonNode> ApplyOkAsync(Task<HttpResponseMessage> response) => await OkAsync(await response);

    protected async Task<string> ReasonOfAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal("COUPON_INVALID", problem["code"]!.GetValue<string>());
        return problem["reason"]!.GetValue<string>();
    }

    protected Task<long> RedemptionsAsync(string where = "released_at IS NULL") => CountAsync("sales.coupon_redemptions", where);

    protected static string Iso(DateTimeOffset value) => value.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
}
