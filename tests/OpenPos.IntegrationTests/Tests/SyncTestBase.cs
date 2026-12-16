// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the offline sync tests: a terminal with an open session, the push envelope and the documents of an offline sale.</summary>
public abstract class SyncTestBase(OpenPosFixture fixture) : MarketingTestBase(fixture)
{
    protected const string DeviceTokenHeader = "X-Device-Token";

    /// <summary>A terminal with an open cash session and a taxless product.</summary>
    protected sealed record Rig(CashierSession Cashier, Guid SessionId, Product Product)
    {
        public Guid TerminalId => Cashier.TerminalId;

        public string Token => Cashier.DeviceToken;
    }

    protected async Task<Rig> NewRigAsync(string price = "3500.0000")
    {
        var cashier = await CreateCashierClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);
        var product = await PlainProductAsync("Café", price);
        return new Rig(cashier, IdOf(session), product);
    }

    protected Task<HttpResponseMessage> DeviceAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Add(DeviceTokenHeader, token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return Client.SendAsync(request);
    }

    protected static object Op(Guid opId, string type, object payload, DateTimeOffset? createdAt = null) =>
        new { op_id = opId, type, client_created_at = createdAt ?? DateTimeOffset.UtcNow.AddMinutes(-1), payload };

    protected static Guid OpIdAt(DateTimeOffset at) => Guid.CreateVersion7(at);

    protected static string M(decimal value) => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

    protected static object SaleLine(Product product, decimal unitPrice, decimal quantity, decimal tax = 0m, object? taxes = null)
    {
        var gross = unitPrice * quantity;
        return new
        {
            id = Guid.NewGuid(),
            variant_id = product.VariantId,
            quantity = quantity.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
            unit_price = M(unitPrice),
            gross_amount = M(gross),
            discount_amount = M(0),
            document_discount_share = M(0),
            net_amount = M(gross),
            tax_amount = M(tax),
            total = M(gross + tax),
            taxes = taxes ?? Array.Empty<object>(),
        };
    }

    protected static object SaleDoc(Rig rig, Guid saleId, string ticket, object[] lines, decimal total, Guid? blockId = null, Guid? customerId = null, string? couponCode = null, object? documentDiscount = null, decimal subtotal = -1m, decimal tax = 0m, decimal discount = 0m, string? method = null, string? snapshot = "v1", Guid? cashierId = null)
    {
        var payment = new { id = Guid.NewGuid(), method_id = method is null ? PaymentMethodIds.Cash : Guid.Parse(method), amount = M(total), tendered = M(total), reference = (string?)null };
        return new
        {
            sale = new
            {
                id = saleId,
                cash_session_id = rig.SessionId,
                cashier_id = cashierId ?? rig.Cashier.User.Id,
                customer_id = customerId,
                ticket_number = ticket,
                ticket_block_id = blockId,
                catalog_snapshot_version = snapshot,
                lines,
                document_discount = documentDiscount,
                coupon_code = couponCode,
                totals = new { subtotal = M(subtotal < 0 ? total - tax : subtotal), discount_total = M(discount), tax_total = M(tax), total = M(total), rounding_adjustment = M(0) },
                payments = new[] { payment },
            },
        };
    }

    protected object SimpleSaleOp(Rig rig, Guid opId, string ticket, decimal unitPrice = 3500m, decimal quantity = 1m, Guid? blockId = null, Guid? saleId = null, Guid? customerId = null, DateTimeOffset? createdAt = null) =>
        Op(opId, "sale.completed_offline", SaleDoc(rig, saleId ?? Guid.NewGuid(), ticket, [SaleLine(rig.Product, unitPrice, quantity)], unitPrice * quantity, blockId, customerId), createdAt);

    protected async Task<JsonNode> PushAsync(Rig rig, params object[] operations) => await PushAsync(rig.Token, rig.TerminalId, operations);

    protected async Task<JsonNode> PushAsync(string token, Guid terminalId, object[] operations)
    {
        var response = await DeviceAsync(HttpMethod.Post, "/api/v1/sync/push", token, new { terminal_id = terminalId, operations });
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    protected static string StatusOf(JsonNode response, int index) => response["results"]![index]!["status"]!.GetValue<string>();

    protected static string ErrorCodeOf(JsonNode response, int index) => response["results"]![index]!["error"]!["code"]!.GetValue<string>();

    protected async Task<(Guid Id, string Prefix, long From, long To)> ReserveBlockAsync(Rig rig)
    {
        var response = await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/ticket-blocks", rig.Token);
        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        var block = await ReadAsync(response);
        return (block["id"]!.GetValue<Guid>(), block["prefix"]!.GetValue<string>(), block["range_from"]!.GetValue<long>(), block["range_to"]!.GetValue<long>());
    }

    protected static string TicketOf(string prefix, long number) => prefix + number.ToString("D8", System.Globalization.CultureInfo.InvariantCulture);

    protected Task<long> SalesCountAsync() => CountAsync("sales.sales");
}
