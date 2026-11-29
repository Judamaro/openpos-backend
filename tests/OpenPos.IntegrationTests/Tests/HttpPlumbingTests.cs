// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-01 and OSS-03: rate limiting with its headers, CORS, X-Request-Id, the Deprecation plumbing and localized problem titles.</summary>
[Collection(ApiCollection.Name)]
public sealed class HttpPlumbingTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task AvoidTheMinuteBoundaryAsync()
    {
        var seconds = DateTimeOffset.UtcNow.Second;
        if (seconds > 50)
        {
            await Task.Delay(TimeSpan.FromSeconds(61 - seconds));
        }
    }

    [Fact]
    public async Task PublicEndpoints_BeyondThePerIpLimit_Answer429WithRetryAfterAndRateLimitHeaders()
    {
        await AvoidTheMinuteBoundaryAsync();
        await SetSetupCompletedAsync();
        using var factory = Fixture.Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:PublicPerMinute", "3"));
        using var client = factory.CreateClient();

        var responses = new List<HttpResponseMessage>();
        for (var call = 0; call < 4; call++)
        {
            responses.Add(await client.GetAsync("/api/v1/_probe/public"));
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], responses.Select(response => response.StatusCode).ToArray());
        Assert.Equal(["2", "1", "0", "0"], responses.Select(response => response.Headers.GetValues("RateLimit-Remaining").Single()).ToArray());
        Assert.All(responses, response => Assert.Equal("3", response.Headers.GetValues("RateLimit-Limit").Single()));
        var reset = int.Parse(responses[3].Headers.GetValues("RateLimit-Reset").Single(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(reset, 1, 60);
        Assert.Equal(reset, (int)responses[3].Headers.RetryAfter!.Delta!.Value.TotalSeconds);
        var problem = JsonNode.Parse(await responses[3].Content.ReadAsStringAsync())!;
        Assert.Equal("RATE_LIMITED", problem["code"]!.GetValue<string>());
        for (var call = 0; call < 6; call++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        }
    }

    [Fact]
    public async Task ApiKeys_AreLimitedPerKeyAndOtherKeysAndUsersAreNotAffected()
    {
        await AvoidTheMinuteBoundaryAsync();
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var first = await NewKeyAsync(admin);
        var second = await NewKeyAsync(admin);
        using var factory = Fixture.Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:ApiKeyPerMinute", "3"));
        using var one = KeyClient(factory, first);
        using var two = KeyClient(factory, second);

        var statuses = new List<HttpStatusCode>();
        for (var call = 0; call < 4; call++)
        {
            statuses.Add((await one.GetAsync("/api/v1/users")).StatusCode);
        }

        var limited = await one.GetAsync("/api/v1/users");
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses.ToArray());
        Assert.Equal("3", limited.Headers.GetValues("RateLimit-Limit").Single());
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, (await two.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal("1", (await two.GetAsync("/api/v1/users")).Headers.GetValues("RateLimit-Remaining").Single());
        for (var call = 0; call < 5; call++)
        {
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/users")).StatusCode);
        }
    }

    private async Task<string> NewKeyAsync(HttpClient admin)
    {
        var role = $"svc-{Guid.NewGuid().ToString("N")[..8]}";
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/roles", new { code = role, name = role, permissions = new[] { "users.read" } }, Json)).StatusCode);
        var user = await admin.PostAsJsonAsync("/api/v1/users", new { username = $"bot-{role}", full_name = "Bot", is_service_account = true, roles = new[] { new { role_code = role } } }, Json);
        var userId = JsonNode.Parse(await user.Content.ReadAsStringAsync())!["id"]!.GetValue<Guid>();
        var key = await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "k", user_id = userId }, Json);
        return JsonNode.Parse(await key.Content.ReadAsStringAsync())!["secret"]!.GetValue<string>();
    }

    private static HttpClient KeyClient(WebApplicationFactory<Program> factory, string key)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key);
        return client;
    }

    [Fact]
    public async Task Cors_AllowsOnlyTheConfiguredFrontendOrigin()
    {
        await SetSetupCompletedAsync();
        using var allowed = new HttpRequestMessage(HttpMethod.Options, "/api/v1/setup/status");
        allowed.Headers.Add("Origin", "http://localhost:3000");
        allowed.Headers.Add("Access-Control-Request-Method", "GET");
        using var foreign = new HttpRequestMessage(HttpMethod.Options, "/api/v1/setup/status");
        foreign.Headers.Add("Origin", "https://evil.example");
        foreign.Headers.Add("Access-Control-Request-Method", "GET");

        var yes = await NewClient().SendAsync(allowed);
        var no = await NewClient().SendAsync(foreign);

        Assert.Equal("http://localhost:3000", yes.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False(no.Headers.Contains("Access-Control-Allow-Origin"));
        using var simple = new HttpRequestMessage(HttpMethod.Get, "/api/v1/setup/status");
        simple.Headers.Add("Origin", "http://localhost:3000");
        var exposed = (await NewClient().SendAsync(simple)).Headers.GetValues("Access-Control-Expose-Headers").Single();
        Assert.Contains("X-Request-Id", exposed);
        Assert.Contains("RateLimit-Remaining", exposed);
    }

    [Fact]
    public async Task RequestId_IsEchoedWhenSaneGeneratedOtherwiseAndPresentOnErrors()
    {
        await SetSetupCompletedAsync();
        using var sane = new HttpRequestMessage(HttpMethod.Get, "/api/v1/_probe/public");
        sane.Headers.Add("X-Request-Id", "client-trace-42");
        using var insane = new HttpRequestMessage(HttpMethod.Get, "/api/v1/_probe/public");
        insane.Headers.Add("X-Request-Id", "bad id with spaces & symbols!");

        var echoed = await NewClient().SendAsync(sane);
        var replaced = await NewClient().SendAsync(insane);
        var generated = await NewClient().GetAsync("/api/v1/_probe/public");
        var error = await NewClient().GetAsync("/api/v1/_probe/domain-error");

        Assert.Equal("client-trace-42", echoed.Headers.GetValues("X-Request-Id").Single());
        Assert.NotEqual("bad id with spaces & symbols!", replaced.Headers.GetValues("X-Request-Id").Single());
        Assert.Equal(32, generated.Headers.GetValues("X-Request-Id").Single().Length);
        Assert.Equal(error.Headers.GetValues("X-Request-Id").Single(), JsonNode.Parse(await error.Content.ReadAsStringAsync())!["request_id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Deprecation_HeadersAppearOnlyOnEndpointsMarkedDeprecated()
    {
        await SetSetupCompletedAsync();

        var deprecated = await NewClient().GetAsync("/api/v1/_probe/deprecated");
        var normal = await NewClient().GetAsync("/api/v1/_probe/public");

        Assert.Equal("@" + new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds(), deprecated.Headers.GetValues("Deprecation").Single());
        Assert.Contains("2027", deprecated.Headers.GetValues("Sunset").Single());
        Assert.False(normal.Headers.Contains("Deprecation"));
    }

    [Theory]
    [InlineData("en", "The system is under maintenance")]
    [InlineData("es", "El sistema está en mantenimiento")]
    [InlineData("fr-FR,de;q=0.5", "El sistema está en mantenimiento")]
    public async Task ProblemTitles_AreLocalizedFromAcceptLanguage(string language, string title)
    {
        await CompleteSetupAsync();
        var maintenance = Services.GetRequiredService<IMaintenanceSwitch>();
        await maintenance.SetAsync(true, CancellationToken.None);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users");
            request.Headers.TryAddWithoutValidation("Accept-Language", language);
            var response = await NewClient().SendAsync(request);

            var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
            Assert.Equal(title, problem["title"]!.GetValue<string>());
            Assert.Equal("MAINTENANCE_MODE", problem["code"]!.GetValue<string>());
        }
        finally
        {
            await maintenance.SetAsync(false, CancellationToken.None);
        }
    }
}
