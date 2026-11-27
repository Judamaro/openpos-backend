// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Cash.Contracts;
using OpenPos.SharedKernel.Results;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>
/// Helpers of the cash tests. Sales does not exist yet, so the money side of a sale is driven through the public contract
/// (<see cref="ICashLedger"/>, <see cref="ICashSessionGateway"/>) exactly like Sales will call it; everything else goes through the API.
/// </summary>
public abstract class CashTestBase(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    protected const string Fondo = "100000.0000";

    protected SalesStubs SalesStub => Services.GetRequiredService<SalesStubs>();

    protected static string Money(decimal value) => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

    protected static decimal Dec(JsonNode? node) => decimal.Parse(node!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);

    // ----- requests -----------------------------------------------------------------------------------------------------------

    protected static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, object? body = null, string? overrideToken = null, string? idempotencyKey = null, string? accept = null)
        => SendCoreAsync(client, method, url, body, overrideToken, idempotencyKey, accept);

    private static Task<HttpResponseMessage> SendCoreAsync(HttpClient client, HttpMethod method, string url, object? body, string? overrideToken, string? idempotencyKey, string? accept)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (overrideToken is not null)
        {
            request.Headers.Add("X-Override-Token", overrideToken);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        if (accept is not null)
        {
            request.Headers.Accept.ParseAdd(accept);
        }

        return client.SendAsync(request);
    }

    protected static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object? body = null, string? overrideToken = null, string? idempotencyKey = null) =>
        SendCoreAsync(client, HttpMethod.Post, url, body ?? new { }, overrideToken, idempotencyKey, null);

    protected static Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string? accept = null) => SendCoreAsync(client, HttpMethod.Get, url, null, null, null, accept);

    protected async Task<JsonNode> OkAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    protected async Task<(HttpStatusCode Status, string Code)> FailureAsync(HttpResponseMessage response)
    {
        var body = await ReadAsync(response);
        return (response.StatusCode, body["code"]?.GetValue<string>() ?? "?");
    }

    // ----- sessions -----------------------------------------------------------------------------------------------------------

    protected Task<HttpResponseMessage> TryOpenAsync(HttpClient client, Guid registerId, string? openingFloat = Fondo, string? note = null, object? breakdown = null, string? idempotencyKey = null) =>
        PostAsync(client, "/api/v1/cash-sessions", new { register_id = registerId, opening_float = openingFloat, opening_breakdown = breakdown, note }, null, idempotencyKey);

    protected async Task<JsonNode> OpenAsync(HttpClient client, Guid registerId, string? openingFloat = Fondo, string? note = null, object? breakdown = null) =>
        await OkAsync(await TryOpenAsync(client, registerId, openingFloat, note, breakdown), HttpStatusCode.Created);

    protected static Guid IdOf(JsonNode node) => node["id"]!.GetValue<Guid>();

    protected Task<JsonNode> GetSessionAsync(HttpClient client, Guid sessionId) => GetOkAsync(client, $"/api/v1/cash-sessions/{sessionId}");

    protected async Task<JsonNode> GetOkAsync(HttpClient client, string url) => await OkAsync(await GetAsync(client, url));

    protected Task<HttpResponseMessage> StartClosingAsync(HttpClient client, Guid sessionId) => PostAsync(client, $"/api/v1/cash-sessions/{sessionId}/start-closing");

    protected Task<HttpResponseMessage> DeclareAsync(HttpClient client, Guid sessionId, string counted, string floatLeft = "50000.0000", object? methodCounts = null, object? breakdown = null) =>
        PostAsync(client, $"/api/v1/cash-sessions/{sessionId}/declare", new { counted_cash = counted, float_left = floatLeft, method_counts = methodCounts, breakdown });

    protected Task<HttpResponseMessage> CloseAsync(HttpClient client, Guid sessionId, string? note = null, string? overrideToken = null) =>
        PostAsync(client, $"/api/v1/cash-sessions/{sessionId}/close", new { note }, overrideToken);

    /// <summary>start-closing, declare and close in one go; the closing must succeed.</summary>
    protected async Task<JsonNode> CloseSessionAsync(HttpClient client, Guid sessionId, string counted, string floatLeft = "50000.0000", string? note = null, string? overrideToken = null, object? methodCounts = null)
    {
        (await StartClosingAsync(client, sessionId)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await OkAsync(await DeclareAsync(client, sessionId, counted, floatLeft, methodCounts));
        return await OkAsync(await CloseAsync(client, sessionId, note, overrideToken));
    }

    protected async Task<string> RequestOverrideAsync(HttpClient client, string supervisorUsername, string pin, string permission)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisorUsername, pin, permission, context = new { source = "cash-tests" } }, Json);
        return (await OkAsync(response))["override_token"]!.GetValue<string>();
    }

    // ----- the sales side, through the public contracts -----------------------------------------------------------------------

    protected Task<T> WithLedgerAsync<T>(Func<ICashLedger, Task<T>> action) => WithScopeAsync(sp => action(sp.GetRequiredService<ICashLedger>()));

    protected async Task SellAsync(Guid sessionId, decimal amount, decimal? tendered = null, decimal change = 0m, Guid? saleId = null)
    {
        var result = await WithLedgerAsync(l => l.RecordSalePaymentsAsync(sessionId, saleId ?? Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, amount, tendered, change)]));
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Code : string.Empty);
    }

    protected async Task SellByCardAsync(Guid sessionId, decimal amount, Guid? saleId = null)
    {
        var result = await WithLedgerAsync(l => l.RecordSalePaymentsAsync(sessionId, saleId ?? Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Card, PaymentMethodKind.Card, amount)]));
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Code : string.Empty);
    }

    protected Task<Result<CashSessionInfo>> EnsureCanSellAsync(Guid sessionId, Guid cashierId, bool canUseShared = false) =>
        WithScopeAsync(sp => sp.GetRequiredService<ICashSessionGateway>().EnsureCanSellAsync(sessionId, cashierId, canUseShared));

    // ----- movements ----------------------------------------------------------------------------------------------------------

    protected Task<HttpResponseMessage> MoveAsync(HttpClient client, Guid sessionId, string type, string amount, string? reason, string? note = null, string? overrideToken = null, string? idempotencyKey = null, string? referenceType = null, Guid? referenceId = null) =>
        PostAsync(client, $"/api/v1/cash-sessions/{sessionId}/movements", new { type, amount, reason_code = reason, note, reference_type = referenceType, reference_id = referenceId }, overrideToken, idempotencyKey);

    // ----- direct reads -------------------------------------------------------------------------------------------------------

    protected Task<decimal> ExpectedViaApiAsync(HttpClient admin, Guid sessionId) => GetSessionAsync(admin, sessionId).ContinueWith(t => Dec(t.Result["summary"]!["expected_cash"]));

    protected Task<long> LedgerCountAsync(Guid sessionId, string? type = null) =>
        ScalarAsync<long>("SELECT count(*) FROM cash.cash_session_entries WHERE session_id = @s AND (@t::text IS NULL OR type = @t)", ("s", sessionId), ("t", type));

    protected Task<long> OutboxCountAsync(string type) => ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = @t", ("t", type));

    protected Task<long> AuditCountAsync(string action) => ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = @a", ("a", action));

    protected Task<int> DispatchOutboxAsync() => WithScopeAsync(sp => sp.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync());

    protected Task<bool> TransactionIsOpenAsync() => WithScopeAsync(sp => Task.FromResult(sp.GetRequiredService<IUnitOfWork>().IsActive));
}
