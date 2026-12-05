// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-02: the fan-out of the outbox, the signed deliveries, retries, the dead letter queue, ordering, suspension, ping, redelivery and secret rotation.</summary>
[Collection(ApiCollection.Name)]
public sealed class WebhookDeliveryTests(OpenPosFixture fixture) : WebhookTestBase(fixture)
{
    private const string TestEvent = "test.happened";

    [Fact]
    public async Task CompletingASale_DeliversASignedSaleCompletedThatTheReceiverCanVerify()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        await using var other = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, "sale.completed");
        await CreateWebhookAsync(admin, other.Url, "customer.*", "sale.voided");
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "11900.0000");
        var sale = await SaleOfAsync(till.Client, product);

        var done = await CompleteAsync(till.Client, sale, CashPayment("11900.0000", "11900.0000"));
        await DrainAsync();

        var request = Assert.Single(receiver.Requests);
        Assert.Empty(other.Requests);
        var envelope = request.Json;
        Assert.Equal("sale.completed", envelope["type"]!.GetValue<string>());
        Assert.Equal(IdOf(done), envelope["payload"]!["sale_id"]!.GetValue<Guid>());
        Assert.Equal(1, envelope["schema_version"]!.GetValue<int>());
        Assert.NotNull(envelope["occurred_at"]);
        Assert.Equal(envelope["id"]!.GetValue<string>(), request.Header("X-POS-Event-Id"));
        Assert.Equal("sale.completed", request.Header("X-POS-Event-Type"));
        Assert.StartsWith("application/json", request.Header("Content-Type"));
        Assert.StartsWith("OpenPOS/", request.Header("User-Agent"));
        Assert.InRange(long.Parse(request.Header("X-POS-Timestamp")), Clock.UtcNow.ToUnixTimeSeconds() - 10, Clock.UtcNow.ToUnixTimeSeconds() + 10);
        Assert.Equal(ExpectedSignature(Secret(webhook), request), request.Header("X-POS-Signature"));

        var delivery = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Equal("SUCCEEDED", delivery["status"]!.GetValue<string>());
        Assert.Equal(request.Header("X-POS-Delivery-Id"), delivery["id"]!.GetValue<string>());
        Assert.Equal(1, delivery["attempt_count"]!.GetValue<int>());
        Assert.Equal(IdOf(done).ToString(), delivery["entity_key"]!.GetValue<string>());
        var attempt = delivery["attempts"]![0]!;
        Assert.Equal(1, attempt["attempt"]!.GetValue<int>());
        Assert.Equal("SUCCEEDED", attempt["status"]!.GetValue<string>());
        Assert.Equal(200, attempt["response_code"]!.GetValue<int>());
        Assert.Equal("ok", attempt["response_excerpt"]!.GetValue<string>());
        Assert.NotNull(attempt["response_ms"]);
    }

    [Fact]
    public async Task ARetryAfterAFailure_IsScheduledInAboutThirtySecondsAndSucceedsLater()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        receiver.AnswerWith(500);
        await PublishTestEventAsync("one");

        await DrainAsync();

        var first = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Equal("RETRYING", first["status"]!.GetValue<string>());
        Assert.Equal(1, first["attempt_count"]!.GetValue<int>());
        Assert.Equal("FAILED", first["attempts"]![0]!["status"]!.GetValue<string>());
        Assert.Equal(500, first["attempts"]![0]!["response_code"]!.GetValue<int>());
        Assert.Equal("HTTP 500", first["last_error"]!.GetValue<string>());
        var wait = first["next_attempt_at"]!.GetValue<DateTimeOffset>() - Clock.UtcNow;
        Assert.InRange(wait.TotalSeconds, 24, 36);
        Assert.Equal(1, (await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}")))["consecutive_failures"]!.GetValue<int>());

        await DrainAsync(); // not due yet
        Assert.Single(receiver.Requests);

        receiver.AnswerWith(200);
        Clock.Advance(TimeSpan.FromSeconds(40));
        await DrainAsync();

        var second = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Equal("SUCCEEDED", second["status"]!.GetValue<string>());
        Assert.Equal(2, second["attempt_count"]!.GetValue<int>());
        Assert.Equal(2, second["attempts"]!.AsArray().Count);
        Assert.Equal(2, receiver.Requests.Count);
        Assert.Equal(receiver.Requests[0].Header("X-POS-Event-Id"), receiver.Requests[1].Header("X-POS-Event-Id"));
        Assert.Equal(0, (await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}")))["consecutive_failures"]!.GetValue<int>());
    }

    [Fact]
    public async Task AfterSevenFailedAttempts_TheDeliveryIsDeadAndDoesNotBlockTheNextOneOfTheSameEntity()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        receiver.AnswerWith(503);
        await PublishTestEventAsync("doomed");

        for (var attempt = 1; attempt <= 7; attempt++)
        {
            await DrainAsync();
            Clock.Advance(TimeSpan.FromHours(30));
        }

        var delivery = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Equal("DEAD", delivery["status"]!.GetValue<string>());
        Assert.Equal(7, delivery["attempt_count"]!.GetValue<int>());
        Assert.Null(delivery["next_attempt_at"]);
        Assert.NotNull(delivery["completed_at"]);
        Assert.Equal(7, receiver.Requests.Count);
        await DrainAsync();
        Assert.Equal(7, receiver.Requests.Count);
        Assert.Equal(7, (await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}")))["consecutive_failures"]!.GetValue<int>());

        var dead = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddMinutes(-2), "DEAD");
        var next = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddMinutes(-1));
        receiver.AnswerWith(200);
        await DrainAsync();

        Assert.Equal("DEAD", await StatusOfAsync(dead));
        Assert.Equal("SUCCEEDED", await StatusOfAsync(next));
    }

    [Fact]
    public async Task AnUnfinishedDelivery_BlocksTheLaterOnesOfTheSameEntityButNotOtherEntities()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        var first = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddSeconds(-10));
        var second = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddSeconds(-5));
        var other = await InsertDeliveryAsync(WebhookId(webhook), "F", Clock.UtcNow.AddSeconds(-5));
        receiver.Responder = request => request.Header("X-POS-Delivery-Id") == first.ToString() ? (500, "no") : (200, "ok");

        await DrainAsync();

        Assert.Equal("RETRYING", await StatusOfAsync(first));
        Assert.Equal("PENDING", await StatusOfAsync(second));
        Assert.Equal("SUCCEEDED", await StatusOfAsync(other));
        Assert.Equal(2, receiver.Requests.Count);

        receiver.AnswerWith(200);
        Clock.Advance(TimeSpan.FromMinutes(1));
        await DrainAsync();

        Assert.Equal("SUCCEEDED", await StatusOfAsync(first));
        Assert.Equal("SUCCEEDED", await StatusOfAsync(second));
        var order = receiver.Requests.Skip(2).Select(request => request.Header("X-POS-Delivery-Id")).ToList();
        Assert.Equal([first.ToString(), second.ToString()], order);
    }

    [Fact]
    public async Task The50thConsecutiveFailure_SuspendsTheWebhookAndItsPendingDeliveriesWaitUntilItIsReactivated()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        await using var watcher = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        await CreateWebhookAsync(admin, watcher.Url, "webhook.suspended");
        await ExecuteSqlAsync("UPDATE integrations.webhook_subscriptions SET consecutive_failures = 49 WHERE id = @id", ("id", WebhookId(webhook)));
        receiver.AnswerWith(500);
        await PublishTestEventAsync("last straw");

        await DrainAsync();

        var suspended = await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}"));
        Assert.Equal("SUSPENDED", suspended["status"]!.GetValue<string>());
        Assert.Equal(50, suspended["consecutive_failures"]!.GetValue<int>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.webhook.suspended'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'webhook.suspended'"));

        await DrainAsync(); // dispatches webhook.suspended to the watcher, never to the suspended webhook
        var notice = Assert.Single(watcher.Requests).Json;
        Assert.Equal("webhook.suspended", notice["type"]!.GetValue<string>());
        Assert.Equal(WebhookId(webhook), notice["payload"]!["webhook_id"]!.GetValue<Guid>());
        Assert.Equal(50, notice["payload"]!["consecutive_failures"]!.GetValue<int>());

        var pending = await InsertDeliveryAsync(WebhookId(webhook), "Z", Clock.UtcNow);
        await PublishTestEventAsync("while suspended"); // queued, not dropped
        Clock.Advance(TimeSpan.FromMinutes(2));
        await DrainAsync();
        Assert.Single(receiver.Requests);
        Assert.Equal("PENDING", await StatusOfAsync(pending));
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM integrations.webhook_deliveries WHERE subscription_id = @id AND status = 'PENDING'", ("id", WebhookId(webhook))));

        var version = await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}");
        receiver.AnswerWith(200);
        var reactivated = await BodyOfAsync(await CallAsync(admin, HttpMethod.Patch, $"/api/v1/webhooks/{WebhookId(webhook)}", new { status = "ACTIVE" }, version.Headers.ETag!.Tag));
        Assert.Equal(0, reactivated["consecutive_failures"]!.GetValue<int>());
        await DrainAsync();

        Assert.Equal("SUCCEEDED", await StatusOfAsync(pending));
        Assert.Equal(4, receiver.Requests.Count); // the failed one again, the one that was waiting and the one queued while suspended
    }

    [Fact]
    public async Task Test_QueuesAPingForThatWebhookOnlyEvenWhenItIsNotSubscribedToPing()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        await using var other = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, "sale.completed");
        await CreateWebhookAsync(admin, other.Url, "*");
        await DrainAsync(); // the webhook.created events of the two subscriptions
        other.Requests.ToList();
        var before = other.Requests.Count;

        var response = await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhooks/{WebhookId(webhook)}/test");
        var queued = await BodyOfAsync(response, HttpStatusCode.Accepted);
        Assert.Equal("ping", queued["event_type"]!.GetValue<string>());
        Assert.Equal("PENDING", queued["status"]!.GetValue<string>());
        await DrainAsync();

        var request = Assert.Single(receiver.Requests);
        Assert.Equal("ping", request.Header("X-POS-Event-Type"));
        Assert.Equal(WebhookId(webhook), request.Json["payload"]!["webhook_id"]!.GetValue<Guid>());
        Assert.Equal(ExpectedSignature(Secret(webhook), request), request.Header("X-POS-Signature"));
        Assert.Equal(before, other.Requests.Count);
        Assert.Equal("SUCCEEDED", (await OnlyDeliveryAsync(admin, WebhookId(webhook)))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Test_WithADisabledOrSuspendedWebhook_Returns409WebhookNotActive()
    {
        var admin = await CreateAdminClientAsync();
        var webhook = await CreateWebhookAsync(admin, "https://203.0.113.9/hook");
        var url = $"/api/v1/webhooks/{WebhookId(webhook)}";

        await BodyOfAsync(await CallAsync(admin, HttpMethod.Patch, url, new { status = "DISABLED" }, "\"1\""));
        Assert.Equal("WEBHOOK_NOT_ACTIVE", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, url + "/test"), HttpStatusCode.Conflict));

        await ExecuteSqlAsync("UPDATE integrations.webhook_subscriptions SET status = 'SUSPENDED'");
        Assert.Equal("WEBHOOK_NOT_ACTIVE", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, url + "/test"), HttpStatusCode.Conflict));
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhooks/{Guid.NewGuid()}/test")).StatusCode);
    }

    [Fact]
    public async Task Redeliver_QueuesANewDeliveryOfTheSameEventAndRefusesWhileAnotherIsPending()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        await PublishTestEventAsync("again");
        await DrainAsync();
        var original = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Equal("SUCCEEDED", original["status"]!.GetValue<string>());
        var originalId = original["id"]!.GetValue<Guid>();

        var accepted = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhook-deliveries/{originalId}/redeliver"), HttpStatusCode.Accepted);
        var newId = accepted["id"]!.GetValue<Guid>();

        Assert.NotEqual(originalId, newId);
        Assert.Equal(original["event_id"]!.GetValue<string>(), accepted["event_id"]!.GetValue<string>());
        Assert.Equal("PENDING", accepted["status"]!.GetValue<string>());
        Assert.Equal(0, accepted["attempt_count"]!.GetValue<int>());
        Assert.Equal("DELIVERY_IN_PROGRESS", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhook-deliveries/{originalId}/redeliver"), HttpStatusCode.Conflict));
        Assert.Equal("DELIVERY_IN_PROGRESS", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhook-deliveries/{newId}/redeliver"), HttpStatusCode.Conflict));

        await DrainAsync();

        Assert.Equal(2, receiver.Requests.Count);
        Assert.Equal(receiver.Requests[0].Header("X-POS-Event-Id"), receiver.Requests[1].Header("X-POS-Event-Id"));
        Assert.NotEqual(receiver.Requests[0].Header("X-POS-Delivery-Id"), receiver.Requests[1].Header("X-POS-Delivery-Id"));
        var redelivered = (await DeliveriesOfAsync(admin, WebhookId(webhook), "?limit=1"))["data"]![0]!;
        Assert.Equal(newId, redelivered["id"]!.GetValue<Guid>()); // most recent first
        Assert.Equal(1, redelivered["attempts"]![0]!["attempt"]!.GetValue<int>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.webhook.redelivered'"));
        Assert.Equal(HttpStatusCode.NotFound, (await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhook-deliveries/{Guid.NewGuid()}/redeliver")).StatusCode);
    }

    [Fact]
    public async Task Redeliver_OfADeadDelivery_StartsAgainFromTheFirstAttempt()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        var dead = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddMinutes(-1), "DEAD");

        var accepted = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhook-deliveries/{dead}/redeliver"), HttpStatusCode.Accepted);
        await DrainAsync();

        Assert.Equal("SUCCEEDED", await StatusOfAsync(accepted["id"]!.GetValue<Guid>()));
        Assert.Equal(1, await ScalarAsync<int>("SELECT attempts FROM integrations.webhook_deliveries WHERE id = @id", ("id", accepted["id"]!.GetValue<Guid>())));
    }

    [Fact]
    public async Task Redeliver_OfACancelledDeliveryOrToADisabledWebhook_IsRefused()
    {
        var admin = await CreateAdminClientAsync();
        var webhook = await CreateWebhookAsync(admin, "https://203.0.113.9/hook", TestEvent);
        var cancelled = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow, "CANCELLED");
        var dead = await InsertDeliveryAsync(WebhookId(webhook), "F", Clock.UtcNow, "DEAD");

        Assert.Equal("VALIDATION_FAILED", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhook-deliveries/{cancelled}/redeliver"), HttpStatusCode.BadRequest));
        await BodyOfAsync(await CallAsync(admin, HttpMethod.Patch, $"/api/v1/webhooks/{WebhookId(webhook)}", new { status = "DISABLED" }, "\"1\""));
        Assert.Equal("WEBHOOK_NOT_ACTIVE", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhook-deliveries/{dead}/redeliver"), HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task RotatingTheSecret_SignsWithBothSecretsFor24HoursAndThenOnlyWithTheNewOne()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);

        var rotated = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/webhooks/{WebhookId(webhook)}/rotate-secret"));
        Assert.NotEqual(Secret(webhook), Secret(rotated));
        Assert.StartsWith("whsec_", Secret(rotated));
        var expires = rotated["previous_secret_expires_at"]!.GetValue<DateTimeOffset>();
        Assert.InRange((expires - Clock.UtcNow).TotalHours, 23.9, 24.1);
        Assert.Null((await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}")))["secret"]);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.webhook.secret_rotated'"));

        await PublishTestEventAsync("during");
        await DrainAsync();
        var during = Assert.Single(receiver.Requests);
        Assert.Equal($"{ExpectedSignature(Secret(rotated), during)},{ExpectedSignature(Secret(webhook), during)}", during.Header("X-POS-Signature"));

        Clock.Advance(TimeSpan.FromHours(25));
        await PublishTestEventAsync("after");
        await DrainAsync();
        var after = receiver.Requests[1];
        Assert.Equal(ExpectedSignature(Secret(rotated), after), after.Header("X-POS-Signature"));
    }

    [Fact]
    public async Task DisablingAWebhook_CancelsItsPendingDeliveriesAndStopsFanOut()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        receiver.AnswerWith(500);
        await PublishTestEventAsync("a");
        await DrainAsync();
        var pending = await InsertDeliveryAsync(WebhookId(webhook), "P", Clock.UtcNow.AddMinutes(1));
        Assert.Equal(1, await CountAsync("integrations.webhook_deliveries", "status = 'RETRYING'"));

        var disabled = await BodyOfAsync(await CallAsync(admin, HttpMethod.Patch, $"/api/v1/webhooks/{WebhookId(webhook)}", new { status = "DISABLED" }, "\"1\""));
        await PublishTestEventAsync("b");
        Clock.Advance(TimeSpan.FromMinutes(5));
        await DrainAsync();

        Assert.Equal("DISABLED", disabled["status"]!.GetValue<string>());
        Assert.Equal("CANCELLED", await StatusOfAsync(pending));
        Assert.Equal(2, await CountAsync("integrations.webhook_deliveries", "status = 'CANCELLED'"));
        Assert.Equal(2, await CountAsync("integrations.webhook_deliveries"));
        Assert.Single(receiver.Requests);
    }

    [Fact]
    public async Task DeletingAWebhook_CancelsItsPendingDeliveries()
    {
        var admin = await CreateAdminClientAsync();
        var webhook = await CreateWebhookAsync(admin, "https://203.0.113.9/hook", TestEvent);
        var pending = await InsertDeliveryAsync(WebhookId(webhook), "P", Clock.UtcNow.AddMinutes(1));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/webhooks/{WebhookId(webhook)}")).StatusCode);

        Assert.Equal("CANCELLED", await StatusOfAsync(pending));
    }

    [Fact]
    public async Task TheObserver_SeesEventsWithoutAHandlerAndHonorsWildcards()
    {
        var admin = await CreateAdminClientAsync();
        await using var all = await WebhookReceiver.StartAsync();
        await using var prefix = await WebhookReceiver.StartAsync();
        await CreateWebhookAsync(admin, all.Url, "*");
        var second = await CreateWebhookAsync(admin, prefix.Url, "webhook.*");

        await DrainAsync();

        // webhook.created has no handler anywhere, yet both subscriptions (and the second one for its own creation) receive it.
        Assert.Contains(prefix.Requests, request => request.Header("X-POS-Event-Type") == "webhook.created" && request.Json["payload"]!["webhook_id"]!.GetValue<Guid>() == WebhookId(second));
        Assert.Contains(all.Requests, request => request.Header("X-POS-Event-Type") == "webhook.created");

        await PublishTestEventAsync("wild");
        await DrainAsync();

        Assert.Contains(all.Requests, request => request.Header("X-POS-Event-Type") == TestEvent);
        Assert.DoesNotContain(prefix.Requests, request => request.Header("X-POS-Event-Type") == TestEvent);
    }

    [Fact]
    public async Task ARetriedOutboxEvent_DoesNotDuplicateTheDelivery()
    {
        var admin = await CreateAdminClientAsync();
        var webhook = await CreateWebhookAsync(admin, "https://203.0.113.9/hook", TestEvent);
        await PublishTestEventAsync("once");
        await Services.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync();

        await ExecuteSqlAsync("UPDATE platform.outbox SET dispatched_at = NULL WHERE type = 'test.happened'");
        await Services.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync();

        Assert.Single((await DeliveriesOfAsync(admin, WebhookId(webhook)))["data"]!.AsArray());
    }

    [Fact]
    public async Task WithoutTheSecretsKey_TheDeliveryWaitsWithoutConsumingRetriesOrCountingFailures()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        await PublishTestEventAsync("held");
        var key = Options.SecretsKey;
        using (Override(options => options.SecretsKey = null, options => options.SecretsKey = key))
        {
            await DrainAsync();
        }

        var held = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Empty(receiver.Requests);
        Assert.Equal("PENDING", held["status"]!.GetValue<string>());
        Assert.Equal(0, held["attempt_count"]!.GetValue<int>());
        Assert.Contains("SECRETS_KEY_NOT_CONFIGURED", held["attempts"]![0]!["error"]!.GetValue<string>());
        Assert.Equal(0, (await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}")))["consecutive_failures"]!.GetValue<int>());

        Clock.Advance(TimeSpan.FromMinutes(2));
        await DrainAsync();

        Assert.Equal("SUCCEEDED", (await OnlyDeliveryAsync(admin, WebhookId(webhook)))["status"]!.GetValue<string>());
        Assert.Single(receiver.Requests);
    }

    [Fact]
    public async Task ABlockedAddressAtConnectTime_IsAFailureAndNeverReachesTheReceiver()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent); // created while private networks are allowed
        await PublishTestEventAsync("rebinding");
        using (Override(options => options.AllowPrivateNetworks = false, options => options.AllowPrivateNetworks = true))
        {
            await DrainAsync();
        }

        var delivery = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Empty(receiver.Requests);
        Assert.Equal("RETRYING", delivery["status"]!.GetValue<string>());
        Assert.Contains("Blocked", delivery["last_error"]!.GetValue<string>());
        Assert.Equal(1, (await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}")))["consecutive_failures"]!.GetValue<int>());
    }

    [Fact]
    public async Task ARedirect_IsAFailureAndIsNotFollowed()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        receiver.Responder = _ => (302, string.Empty);
        await PublishTestEventAsync("moved");

        await DrainAsync();

        var delivery = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.Equal("RETRYING", delivery["status"]!.GetValue<string>());
        Assert.Equal("HTTP 302", delivery["last_error"]!.GetValue<string>());
        Assert.Single(receiver.Requests);
    }

    [Fact]
    public async Task AnEndpointThatDoesNotAnswerIn10Seconds_IsATimeoutFailure()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        receiver.Delay = TimeSpan.FromSeconds(20);
        await PublishTestEventAsync("slow");

        var started = DateTimeOffset.UtcNow;
        await DrainAsync();

        var delivery = await OnlyDeliveryAsync(admin, WebhookId(webhook));
        Assert.InRange((DateTimeOffset.UtcNow - started).TotalSeconds, 9, 18);
        Assert.Equal("RETRYING", delivery["status"]!.GetValue<string>());
        Assert.StartsWith("Timeout", delivery["last_error"]!.GetValue<string>());
        Assert.Null(delivery["last_response_code"]);
    }

    [Fact]
    public async Task TheResponseExcerpt_KeepsOnlyTheFirst1024Bytes()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        receiver.Responder = _ => (200, new string('x', 5000));
        await PublishTestEventAsync("long answer");

        await DrainAsync();

        var excerpt = (await OnlyDeliveryAsync(admin, WebhookId(webhook)))["attempts"]![0]!["response_excerpt"]!.GetValue<string>();
        Assert.Equal(1024, excerpt.Length);
    }

    [Fact]
    public async Task TwoWorkersProcessingAtOnce_NeverSendTheSameDeliveryTwice()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        for (var index = 0; index < 30; index++)
        {
            await InsertDeliveryAsync(WebhookId(webhook), $"E{index}", Clock.UtcNow.AddSeconds(-index - 1));
        }

        await Task.WhenAll(Deliveries.ProcessPendingAsync(), Deliveries.ProcessPendingAsync(), Deliveries.ProcessPendingAsync());

        Assert.Equal(30, receiver.Requests.Count);
        Assert.Equal(30, receiver.Requests.Select(request => request.Header("X-POS-Delivery-Id")).Distinct().Count());
        Assert.Equal(30, await CountAsync("integrations.webhook_deliveries", "status = 'SUCCEEDED' AND attempts = 1"));
    }

    [Fact]
    public async Task AnExpiredLease_LetsAnotherWorkerTakeTheDelivery()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        var delivery = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddSeconds(-5));
        await ExecuteSqlAsync("UPDATE integrations.webhook_deliveries SET leased_until = @until", ("until", Clock.UtcNow.AddSeconds(20)));

        await DrainAsync();
        Assert.Empty(receiver.Requests);

        Clock.Advance(TimeSpan.FromSeconds(31));
        await DrainAsync();

        Assert.Single(receiver.Requests);
        Assert.Equal("SUCCEEDED", await StatusOfAsync(delivery));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(500)]
    public async Task AStaleClaim_RecordsNothing_AndDoesNotTouchTheFailureCounter(int answer)
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        var delivery = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddSeconds(-5));
        var otherClaim = Clock.UtcNow.AddMinutes(5);
        receiver.Responder = _ =>
        {
            // While this worker is sending, another one claims the delivery again (the lease changes).
            ExecuteSqlAsync("UPDATE integrations.webhook_deliveries SET leased_until = @until WHERE id = @id", ("until", otherClaim), ("id", delivery)).GetAwaiter().GetResult();
            return (answer, "x");
        };

        await DrainAsync();

        Assert.Single(receiver.Requests);
        Assert.Equal("PENDING", await StatusOfAsync(delivery));
        Assert.Equal(0, await CountAsync("integrations.webhook_delivery_attempts", $"delivery_id = '{delivery}'"));
        Assert.Equal(0, await ScalarAsync<int>("SELECT consecutive_failures FROM integrations.webhook_subscriptions WHERE id = @id", ("id", WebhookId(webhook))));
    }

    [Fact]
    public async Task AResponseThatBreaksWhileItsBodyIsRead_IsRecordedAsAFailedAttempt()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        receiver.AbortBody = true;
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        var delivery = await InsertDeliveryAsync(WebhookId(webhook), "E", Clock.UtcNow.AddSeconds(-5));

        await DrainAsync();

        Assert.Equal("RETRYING", await StatusOfAsync(delivery));
        Assert.Equal(1, await CountAsync("integrations.webhook_delivery_attempts", $"delivery_id = '{delivery}' AND status = 'FAILED' AND error IS NOT NULL"));
        Assert.Equal(1, await ScalarAsync<int>("SELECT consecutive_failures FROM integrations.webhook_subscriptions WHERE id = @id", ("id", WebhookId(webhook))));
    }

    [Fact]
    public async Task AClaim_TakesNoMoreDeliveriesThanItSendsInParallel()
    {
        var admin = await CreateAdminClientAsync();
        await using var receiver = await WebhookReceiver.StartAsync();
        var webhook = await CreateWebhookAsync(admin, receiver.Url, TestEvent);
        for (var i = 0; i < 20; i++)
        {
            await InsertDeliveryAsync(WebhookId(webhook), "E" + i, Clock.UtcNow.AddSeconds(-5));
        }

        var leasedWhileSending = new System.Collections.Concurrent.ConcurrentBag<long>();
        receiver.Responder = _ =>
        {
            leasedWhileSending.Add(CountAsync("integrations.webhook_deliveries", "leased_until IS NOT NULL").GetAwaiter().GetResult());
            return (200, "ok");
        };

        await DrainAsync();

        Assert.Equal(20, receiver.Requests.Count);
        Assert.InRange(leasedWhileSending.Max(), 1, 8);
    }

    [Fact]
    public async Task ThePurgeJob_DeletesFinishedDeliveriesOlderThan30DaysWithTheirAttemptsAndKeepsTheRest()
    {
        var admin = await CreateAdminClientAsync();
        var webhook = await CreateWebhookAsync(admin, "https://203.0.113.9/hook", TestEvent);
        var old = await InsertDeliveryAsync(WebhookId(webhook), "old", Clock.UtcNow.AddDays(-40), "SUCCEEDED");
        var oldDead = await InsertDeliveryAsync(WebhookId(webhook), "oldDead", Clock.UtcNow.AddDays(-40), "DEAD");
        var recent = await InsertDeliveryAsync(WebhookId(webhook), "recent", Clock.UtcNow.AddDays(-2), "SUCCEEDED");
        var stillPending = await InsertDeliveryAsync(WebhookId(webhook), "pending", Clock.UtcNow.AddDays(-40));
        await ExecuteSqlAsync("UPDATE integrations.webhook_deliveries SET completed_at = @at WHERE id = ANY(@ids)", ("at", Clock.UtcNow.AddDays(-31)), ("ids", new[] { old, oldDead }));
        await ExecuteSqlAsync("UPDATE integrations.webhook_deliveries SET completed_at = @at WHERE id = @id", ("at", Clock.UtcNow.AddDays(-1)), ("id", recent));
        foreach (var id in new[] { old, recent })
        {
            await ExecuteSqlAsync(
                "INSERT INTO integrations.webhook_delivery_attempts (id, delivery_id, attempt, status, started_at) VALUES (gen_random_uuid(), @id, 1, 'SUCCEEDED', now())",
                ("id", id));
        }

        await WithScopeAsync(sp => sp.GetServices<IScheduledJob>().Single(job => job.Name == "integrations.webhook-deliveries-purge").ExecuteAsync(CancellationToken.None));

        Assert.Null(await StatusOfAsync(old));
        Assert.Null(await StatusOfAsync(oldDead));
        Assert.Equal("SUCCEEDED", await StatusOfAsync(recent));
        Assert.Equal("PENDING", await StatusOfAsync(stillPending));
        Assert.Equal(1, await CountAsync("integrations.webhook_delivery_attempts"));
    }

    [Fact]
    public async Task Deliveries_CanBeFilteredByStatusAndEventType()
    {
        var admin = await CreateAdminClientAsync();
        var webhook = await CreateWebhookAsync(admin, "https://203.0.113.9/hook", TestEvent);
        await InsertDeliveryAsync(WebhookId(webhook), "a", Clock.UtcNow, "DEAD");
        await InsertDeliveryAsync(WebhookId(webhook), "b", Clock.UtcNow, "PENDING", "sale.completed");
        await InsertDeliveryAsync(WebhookId(webhook), "c", Clock.UtcNow, "PENDING");

        Assert.Single((await DeliveriesOfAsync(admin, WebhookId(webhook), "?status=DEAD"))["data"]!.AsArray());
        Assert.Single((await DeliveriesOfAsync(admin, WebhookId(webhook), "?event_type=sale.completed"))["data"]!.AsArray());
        Assert.Equal(3, (await DeliveriesOfAsync(admin, WebhookId(webhook)))["data"]!.AsArray().Count);
        Assert.Equal("VALIDATION_FAILED", await ProblemAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(webhook)}/deliveries?status=NOPE"), HttpStatusCode.BadRequest));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/webhooks/{Guid.NewGuid()}/deliveries")).StatusCode);
    }
}
