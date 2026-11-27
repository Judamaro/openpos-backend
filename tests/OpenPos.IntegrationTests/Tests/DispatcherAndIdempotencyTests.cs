// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Idempotency;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.IntegrationTests.Probe;
using OpenPos.SharedKernel;

namespace OpenPos.IntegrationTests.Tests;

public sealed class DispatcherAndIdempotencyTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Store_returns_New_then_Replay_for_the_same_hash_and_Conflict_for_another()
    {
        await WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<IIdempotencyStore>();
            var key = Guid.NewGuid().ToString();

            (await store.CheckAsync(key, "hash-a")).Outcome.ShouldBe(IdempotencyOutcome.New);

            await store.SaveAsync(key, "hash-a", 200, """{"ok":true}""");
            var replay = await store.CheckAsync(key, "hash-a");
            replay.Outcome.ShouldBe(IdempotencyOutcome.Replay);
            replay.Record!.StatusCode.ShouldBe(200);
            replay.Record.ResponseBody.ShouldBe("""{"ok":true}""");

            (await store.CheckAsync(key, "hash-b")).Outcome.ShouldBe(IdempotencyOutcome.Conflict);

            // First writer wins: a duplicate save is ignored.
            await store.SaveAsync(key, "hash-b", 201, """{"other":1}""");
            (await store.CheckAsync(key, "hash-a")).Record!.ResponseBody.ShouldBe("""{"ok":true}""");
        });
    }

    [Fact]
    public async Task Same_key_and_same_body_replays_the_first_response_without_running_the_handler_again()
    {
        var key = Guid.NewGuid().ToString();

        var first = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("ana", key)));
        var second = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("ana", key)));

        first.IsSuccess.ShouldBeTrue();
        second.IsSuccess.ShouldBeTrue();
        second.Value.ShouldBe(first.Value);
        Counter.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Same_key_with_a_different_body_is_IDEMPOTENCY_CONFLICT()
    {
        var key = Guid.NewGuid().ToString();
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("ana", key)));

        var conflict = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("luis", key)));

        conflict.IsFailure.ShouldBeTrue();
        conflict.Error.Code.ShouldBe(ErrorCodes.IdempotencyConflict);
        Counter.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Commands_without_a_key_are_never_deduplicated()
    {
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("ana", null)));
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("ana", null)));

        Counter.Count.ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.idempotency_keys")).ShouldBe(0);
    }

    [Fact]
    public async Task Failed_commands_are_not_remembered_so_the_client_can_retry()
    {
        var key = Guid.NewGuid().ToString();

        var first = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new FailingIdempotentCommand(key)));
        var second = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new FailingIdempotentCommand(key)));

        first.Error.Code.ShouldBe(ErrorCodes.InsufficientStock);
        second.Error.Code.ShouldBe(ErrorCodes.InsufficientStock);
        Counter.Count.ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.idempotency_keys")).ShouldBe(0);
    }

    [Fact]
    public async Task An_idempotency_key_that_looks_like_a_card_number_is_not_rejected_as_card_data()
    {
        // The dashes of a UUID are digit separators for the PAN detector: about one random UUID in 460 holds a Luhn-valid run of 13 to
        // 19 digits. That made unrelated tests (and real clients) fail at random with SENSITIVE_DATA_REJECTED.
        var key = FindUuidThatLooksLikeACardNumber();
        OpenPos.SharedKernel.Security.SensitiveDataDetector.ContainsPan(key).ShouldBeTrue("the fixture key must trip the detector");

        var first = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("pan-like-key", key)));
        var replay = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("pan-like-key", key)));

        first.IsSuccess.ShouldBeTrue(first.IsFailure ? first.Error.Code : string.Empty);
        replay.IsSuccess.ShouldBeTrue();
        Counter.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Real_card_data_in_an_ordinary_field_is_still_rejected_next_to_an_idempotency_key()
    {
        var result = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("4111 1111 1111 1111", Guid.NewGuid().ToString())));

        result.Error.Code.ShouldBe(ErrorCodes.SensitiveDataRejected);
    }

    private static string FindUuidThatLooksLikeACardNumber()
    {
        var random = new Random(7);
        var bytes = new byte[16];
        for (var attempt = 0; attempt < 5_000_000; attempt++)
        {
            random.NextBytes(bytes);
            var candidate = new Guid(bytes).ToString("D");
            if (OpenPos.SharedKernel.Security.SensitiveDataDetector.ContainsPan(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("No UUID that trips the detector was found.");
    }

    [Fact]
    public async Task Concurrent_requests_with_the_same_key_execute_the_handler_once()
    {
        var key = Guid.NewGuid().ToString();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new CountingCommand("race", key)))));

        results.ShouldAllBe(r => r.IsSuccess);
        results.Select(r => r.Value.Executions).Distinct().Count().ShouldBe(1);
        Counter.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Idempotency_works_end_to_end_over_HTTP_with_the_header()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient();
        var key = Guid.NewGuid().ToString();

        async Task<HttpResponseMessage> Post(string name)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/_probe/idempotent") { Content = JsonContent.Create(new { name }) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request);
        }

        var first = await Post("ana");
        var second = await Post("ana");
        var third = await Post("luis");

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await second.Content.ReadAsStringAsync()).ShouldBe(await first.Content.ReadAsStringAsync());
        third.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        JsonDocument.Parse(await third.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString().ShouldBe("IDEMPOTENCY_CONFLICT");
        Counter.Count.ShouldBe(1);

        using var invalid = new HttpRequestMessage(HttpMethod.Post, "/api/v1/_probe/idempotent") { Content = JsonContent.Create(new { name = "x" }) };
        invalid.Headers.Add("Idempotency-Key", "not-a-uuid");
        (await client.SendAsync(invalid)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Queries_run_through_the_pipeline()
    {
        var result = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Query(new EchoQuery("hello")));
        result.Value.ShouldBe("hello");
    }

    [Fact]
    public async Task Unit_of_work_joins_nested_scopes_and_rolls_back_when_not_committed()
    {
        await WithScopeAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await using (var outer = await uow.BeginAsync())
            {
                outer.IsOwner.ShouldBeTrue();
                await using var inner = await uow.BeginAsync();
                inner.IsOwner.ShouldBeFalse();
                uow.IsActive.ShouldBeTrue();
            }

            uow.IsActive.ShouldBeFalse();
        });
    }
}
