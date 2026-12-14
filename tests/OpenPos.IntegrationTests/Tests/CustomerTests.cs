// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-01: quick customers, normalization, duplicates, the system customer, consent, anonymization and export.</summary>
public sealed class CustomerTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    private async Task<HttpResponseMessage> PostCustomerAsync(HttpClient client, object body) => await client.PostAsJsonAsync("/api/v1/customers", body, Json);

    private async Task<JsonNode> CreateCustomerAsync(HttpClient client, object body)
    {
        var response = await PostCustomerAsync(client, body);
        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    private static Task<HttpResponseMessage> SendRawAsync(HttpClient client, HttpMethod method, string url, object body) =>
        client.SendAsync(new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) });

    private static Guid IdOf(JsonNode node) => node["id"]!.GetValue<Guid>();

    private async Task<(HttpStatusCode Status, string Code, JsonNode Body)> FailureAsync(HttpResponseMessage response)
    {
        var body = await ReadAsync(response);
        return (response.StatusCode, body["code"]?.GetValue<string>() ?? "?", body);
    }

    private async Task<JsonNode[]> SearchAsync(HttpClient client, string query, int? limit = null)
    {
        var response = await client.GetAsync($"/api/v1/customers/search?q={Uri.EscapeDataString(query)}" + (limit is null ? string.Empty : $"&limit={limit}"));
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        return [.. (await ReadAsync(response))["data"]!.AsArray().Select(node => node!)];
    }

    // ----- creating -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_quick_customer_only_needs_a_name()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await PostCustomerAsync(cashier.Client, new { full_name = "Ana Pérez" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("\"1\"", response.Headers.ETag!.Tag);
        Assert.StartsWith("/api/v1/customers/", response.Headers.Location!.ToString());
        var customer = await ReadAsync(response);
        Assert.Equal("Ana Pérez", customer["full_name"]!.GetValue<string>());
        Assert.Equal("PERSON", customer["type"]!.GetValue<string>());
        Assert.False(customer["is_system"]!.GetValue<bool>());
        Assert.Equal("ACTIVE", customer["status"]!.GetValue<string>());
        Assert.False(customer["marketing_opt_in"]!.GetValue<bool>());
        Assert.Null(customer["document_number"]);
        Assert.Null(customer["phone_e164"]);

        var fetched = await cashier.Client.GetAsync($"/api/v1/customers/{IdOf(customer)}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        Assert.Equal("Ana Pérez", (await ReadAsync(fetched))["full_name"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.Client.GetAsync($"/api/v1/customers/{Guid.CreateVersion7()}")).StatusCode);
    }

    [Fact]
    public async Task The_name_is_required()
    {
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostCustomerAsync(cashier.Client, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostCustomerAsync(cashier.Client, new { full_name = "  " })).StatusCode);
    }

    [Fact]
    public async Task The_phone_is_normalized_to_E164_and_the_email_to_lower_case()
    {
        var cashier = await CreateCashierClientAsync();

        var customer = await CreateCustomerAsync(cashier.Client, new { full_name = "Luis", phone = "(300) 123-4567", email = "  Luis.Gomez@Example.COM " });

        Assert.Equal("+573001234567", customer["phone_e164"]!.GetValue<string>());
        Assert.Equal("luis.gomez@example.com", customer["email"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await PostCustomerAsync(cashier.Client, new { full_name = "X", phone = "abc" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostCustomerAsync(cashier.Client, new { full_name = "X", email = "not-an-email" })).StatusCode);
        var foreign = await CreateCustomerAsync(cashier.Client, new { full_name = "Foreign", phone = "+1 415 555 2671" });
        Assert.Equal("+14155552671", foreign["phone_e164"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_customer_can_carry_a_company_a_document_address_and_fiscal_data()
    {
        var cashier = await CreateCashierClientAsync();

        var customer = await CreateCustomerAsync(cashier.Client, new
        {
            type = "COMPANY",
            full_name = "Distribuciones Andinas SAS",
            document_type = "nit",
            document_number = "800.197.268-4",
            address = "Calle 10 # 20-30",
            city = "Medellín",
            tax_regime = "RESPONSABLE_IVA",
            notes = "Cliente mayorista",
            fiscal_data = new { responsibilities = new[] { "O-13", "O-15" }, email_for_invoice = "facturas@andinas.co" },
        });

        Assert.Equal("COMPANY", customer["type"]!.GetValue<string>());
        Assert.Equal("NIT", customer["document_type"]!.GetValue<string>());
        Assert.Equal("800197268-4", customer["document_number"]!.GetValue<string>());
        Assert.Equal("Medellín", customer["city"]!.GetValue<string>());
        Assert.Equal("O-15", customer["fiscal_data"]!["responsibilities"]![1]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await PostCustomerAsync(cashier.Client, new { full_name = "X", fiscal_data = new[] { 1, 2 } })).StatusCode);
    }

    [Fact]
    public async Task The_client_can_choose_the_id_but_not_reuse_one()
    {
        var cashier = await CreateCashierClientAsync();
        var id = Guid.CreateVersion7();

        var created = await CreateCustomerAsync(cashier.Client, new { id, full_name = "Offline" });
        var again = await PostCustomerAsync(cashier.Client, new { id, full_name = "Offline 2" });

        Assert.Equal(id, IdOf(created));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task Creating_publishes_the_event_without_extra_personal_data_and_is_audited()
    {
        var cashier = await CreateCashierClientAsync();

        await CreateCustomerAsync(cashier.Client, new { full_name = "Ana Pérez", phone = "3001234567", email = "ana@example.com" });

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'customer.created'")));
        var payload = (await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'customer.created'"))!;
        Assert.DoesNotContain("ana@example.com", payload);
        Assert.DoesNotContain("3001234567", payload);
        var audit = (await ScalarAsync<string>("SELECT coalesce(after::text, '') FROM platform.audit_log WHERE action = 'customers.customer.created'"))!;
        Assert.DoesNotContain("Ana", audit);
        Assert.DoesNotContain("ana@example.com", audit);
    }

    // ----- documents ----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("CC", "12345", "A cédula")]
    [InlineData("CC", "12345678901", "A cédula")]
    [InlineData("CC", "12AB5678", "A cédula")]
    [InlineData("NIT", "900123456-9", "NIT")]
    [InlineData("NIT", "abc", "NIT")]
    [InlineData("CE", "123", "extranjería")]
    [InlineData("PAS", "AB1", "passport")]
    [InlineData("TI", "123456", "document type")]
    public async Task An_invalid_document_is_rejected(string type, string number, string detailFragment)
    {
        var cashier = await CreateCashierClientAsync();

        var (status, code, body) = await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "X", document_type = type, document_number = number }));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("INVALID_DOCUMENT", code);
        Assert.Contains(detailFragment, body["detail"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_document_type_and_number_go_together()
    {
        var cashier = await CreateCashierClientAsync();

        Assert.Equal("INVALID_DOCUMENT", (await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "X", document_type = "CC" }))).Code);
        Assert.Equal("INVALID_DOCUMENT", (await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "X", document_number = "123456" }))).Code);
    }

    [Theory]
    [InlineData("CC", "1.234.567.890", "1234567890")]
    [InlineData("cc", "123456", "123456")]
    [InlineData("CE", "987654", "987654")]
    [InlineData("PAS", "ab-123 456", "AB123456")]
    [InlineData("NIT", "800.197.268-4", "800197268-4")]
    public async Task Valid_documents_are_normalized(string type, string number, string expected)
    {
        var cashier = await CreateCashierClientAsync();
        var body = new { full_name = "Doc", document_type = type, document_number = number };

        var response = await PostCustomerAsync(cashier.Client, body);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(expected, (await ReadAsync(response))["document_number"]!.GetValue<string>());
    }

    // ----- duplicates ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_same_document_is_a_duplicate_and_names_the_existing_customer()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", document_type = "CC", document_number = "1.234.567" });

        var (status, code, body) = await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Otra Ana", document_type = "CC", document_number = "1234567" }));

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal("CUSTOMER_DUPLICATE", code);
        Assert.Equal(IdOf(first), body["existing_id"]!.GetValue<Guid>());
        Assert.Equal("document", body["field"]!.GetValue<string>());
        var otherType = await PostCustomerAsync(cashier.Client, new { full_name = "Ce", document_type = "CE", document_number = "1234567" });
        Assert.Equal(HttpStatusCode.Created, otherType.StatusCode);
    }

    [Fact]
    public async Task The_same_phone_in_another_format_is_a_duplicate()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", phone = "300 123 4567" });

        foreach (var phone in new[] { "+57 300 123 4567", "3001234567", "(300)123-4567" })
        {
            var (status, code, body) = await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Otra", phone }));
            Assert.Equal(HttpStatusCode.Conflict, status);
            Assert.Equal("CUSTOMER_DUPLICATE", code);
            Assert.Equal(IdOf(first), body["existing_id"]!.GetValue<Guid>());
            Assert.Equal("phone", body["field"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task The_same_email_in_another_case_is_a_duplicate()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", email = "ana@example.com" });

        var (status, code, body) = await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Otra", email = "ANA@Example.com" }));

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal("CUSTOMER_DUPLICATE", code);
        Assert.Equal(IdOf(first), body["existing_id"]!.GetValue<Guid>());
        Assert.Equal("email", body["field"]!.GetValue<string>());
    }

    [Fact]
    public async Task Simultaneous_creations_of_the_same_customer_leave_one_row()
    {
        var cashier = await CreateCashierClientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => PostCustomerAsync(cashier.Client, new { full_name = $"Racer {index}", phone = "3109998877", email = "racer@example.com" })));

        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        var losers = responses.Where(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(7, losers.Count);
        var winner = IdOf(await ReadAsync(responses.Single(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created)));
        foreach (var loser in losers)
        {
            var body = await ReadAsync(loser);
            Assert.Equal("CUSTOMER_DUPLICATE", body["code"]!.GetValue<string>());
            Assert.Equal(winner, body["existing_id"]!.GetValue<Guid>());
        }

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE NOT is_system")));
    }

    [Fact]
    public async Task The_database_enforces_the_unique_values_too()
    {
        var cashier = await CreateCashierClientAsync();
        await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", phone = "3001112233", email = "ana@example.com", document_type = "CC", document_number = "5550001" });

        async Task Insert(string column, string value)
        {
            var sql = column == "document"
                ? "INSERT INTO customers.customers (id, type, full_name, document_type, document_number, is_system, status, marketing_opt_in, search_text, created_at, updated_at, version) VALUES (gen_random_uuid(), 'PERSON', 'X', 'CC', @v, false, 'ACTIVE', false, 'x', now(), now(), 1)"
                : $"INSERT INTO customers.customers (id, type, full_name, {column}, is_system, status, marketing_opt_in, search_text, created_at, updated_at, version) VALUES (gen_random_uuid(), 'PERSON', 'X', @v, false, 'ACTIVE', false, 'x', now(), now(), 1)";
            await ExecuteSqlAsync(sql, ("v", value));
        }

        foreach (var (column, value) in new[] { ("document", "5550001"), ("phone_e164", "+573001112233"), ("email", "ANA@example.com") })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => Insert(column, value));
            Assert.True(PostgresErrorCodes.UniqueViolation == ex.SqlState, column);
        }
    }

    // ----- search -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Search_is_accent_and_case_insensitive_over_name_document_phone_and_email()
    {
        var cashier = await CreateCashierClientAsync();
        var jose = await CreateCustomerAsync(cashier.Client, new { full_name = "José Ángel Peña", document_type = "CC", document_number = "79123456", phone = "3201234567", email = "jose.pena@correo.co" });
        await CreateCustomerAsync(cashier.Client, new { full_name = "María Gómez", phone = "3007654321" });

        foreach (var query in new[] { "jose", "JOSÉ", "angel pena", "peña", "pena jose", "79123456", "7912", "320 123 4567", "+57 320 123 4567", "3201234567", "jose.pena@", "correo.co" })
        {
            var found = await SearchAsync(cashier.Client, query);
            Assert.True((found.Select(IdOf)).Contains(IdOf(jose)), $"query '{query}'");
            Assert.True(1 == found.Length, $"query '{query}'");
        }

        Assert.Equal("María Gómez", (await SearchAsync(cashier.Client, "gomez")).Single()["full_name"]!.GetValue<string>());
        Assert.Empty((await SearchAsync(cashier.Client, "zzzz")));
        Assert.Empty((await SearchAsync(cashier.Client, "  ")));
    }

    [Fact]
    public async Task Search_returns_a_limited_list_ordered_by_name_and_finds_the_system_customer()
    {
        var cashier = await CreateCashierClientAsync();
        foreach (var name in new[] { "Carlos 3", "Carlos 1", "Carlos 2", "Carlos 5", "Carlos 4" })
        {
            await CreateCustomerAsync(cashier.Client, new { full_name = name });
        }

        var found = await SearchAsync(cashier.Client, "carlos", limit: 3);

        Assert.Equal(new[] { "Carlos 1", "Carlos 2", "Carlos 3" }, found.Select(node => node["full_name"]!.GetValue<string>()).ToArray());
        Assert.Equal(5, (await SearchAsync(cashier.Client, "carlos")).Length);
        var system = (await SearchAsync(cashier.Client, "consumidor")).Single();
        Assert.Equal(CustomerIds.ConsumidorFinal, IdOf(system));
        Assert.True(system["is_system"]!.GetValue<bool>());
        Assert.Equal(5, (await SearchAsync(cashier.Client, "carlos", limit: 1000)).Length);
    }

    [Fact]
    public async Task Search_treats_wildcards_literally()
    {
        var cashier = await CreateCashierClientAsync();
        await CreateCustomerAsync(cashier.Client, new { full_name = "Ana 100% Real" });
        await CreateCustomerAsync(cashier.Client, new { full_name = "Ana Otra" });

        Assert.Single((await SearchAsync(cashier.Client, "100%")));
        Assert.Single((await SearchAsync(cashier.Client, "%")));
        Assert.Empty((await SearchAsync(cashier.Client, "a_a")));
    }

    // ----- the system customer ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Consumidor_final_exists_with_a_well_known_id_and_cannot_be_changed_or_anonymized()
    {
        var admin = await CreateAdminClientAsync();
        var url = $"/api/v1/customers/{CustomerIds.ConsumidorFinal}";

        var response = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var system = await ReadAsync(response);
        Assert.Equal("Consumidor final", system["full_name"]!.GetValue<string>());
        Assert.True(system["is_system"]!.GetValue<bool>());

        var patch = await PatchAsync(admin, url, new { full_name = "Otro" }, response.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.Conflict, patch.StatusCode);
        Assert.Equal("SYSTEM_CUSTOMER_IMMUTABLE", (await FailureAsync(patch)).Item2);
        var anonymize = await admin.PostAsync(url + "/anonymize", null);
        Assert.Equal("SYSTEM_CUSTOMER_IMMUTABLE", (await FailureAsync(anonymize)).Item2);
        Assert.Equal("Consumidor final", (await ScalarAsync<string>("SELECT full_name FROM customers.customers WHERE id = @i", ("i", CustomerIds.ConsumidorFinal))));
    }

    [Fact]
    public async Task The_customer_directory_contract_resolves_customers_for_sales()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var ana = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", document_type = "CC", document_number = "1234567" });
        var gone = await CreateCustomerAsync(cashier.Client, new { full_name = "Gone" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{IdOf(gone)}/anonymize", null)).StatusCode);

        var result = await WithScopeAsync(async sp =>
        {
            var directory = sp.GetRequiredService<ICustomerDirectory>();
            return (
                await directory.GetAsync(CustomerIds.ConsumidorFinal),
                await directory.GetAsync(IdOf(ana)),
                await directory.GetAsync(IdOf(gone)),
                await directory.GetAsync(Guid.CreateVersion7()),
                await directory.GetManyAsync([CustomerIds.ConsumidorFinal, IdOf(ana), Guid.CreateVersion7()]));
        });

        Assert.True(result.Item1!.IsSystem);
        Assert.Equal("Consumidor final", result.Item1.DisplayName);
        Assert.Equal("1234567", result.Item2!.DocumentNumber);
        Assert.False(result.Item2.IsAnonymized);
        Assert.True(result.Item3!.IsAnonymized);
        Assert.Equal("Cliente anonimizado", result.Item3.DisplayName);
        Assert.Null(result.Item4);
        Assert.Equal(2, result.Item5.Count);
    }

    // ----- updating -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Patching_needs_if_match_and_changes_only_what_is_sent()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233", email = "ana@example.com", city = "Cali" });
        var url = $"/api/v1/customers/{IdOf(created)}";

        Assert.Equal((HttpStatusCode)428, (await SendRawAsync(admin, HttpMethod.Patch, url, new { city = "Bogotá" })).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await PatchAsync(admin, url, new { city = "Bogotá" }, "\"7\"")).StatusCode);

        var patched = await PatchAsync(admin, url, new { city = "Bogotá", notes = "VIP" }, "\"1\"");
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        Assert.Equal("\"2\"", patched.Headers.ETag!.Tag);
        var body = await ReadAsync(patched);
        Assert.Equal("Bogotá", body["city"]!.GetValue<string>());
        Assert.Equal("VIP", body["notes"]!.GetValue<string>());
        Assert.Equal("+573001112233", body["phone_e164"]!.GetValue<string>());
        Assert.Equal(2, body["version"]!.GetValue<int>());

        var noop = await PatchAsync(admin, url, new { city = "Bogotá" }, "\"2\"");
        Assert.Equal(HttpStatusCode.OK, noop.StatusCode);
        Assert.Equal(2, (await ReadAsync(noop))["version"]!.GetValue<int>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'customer.updated'")));
    }

    [Fact]
    public async Task A_field_sent_as_null_is_cleared_and_its_unique_value_is_released()
    {
        var admin = await CreateAdminClientAsync();
        var first = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233" });

        var cleared = await PatchAsync(admin, $"/api/v1/customers/{IdOf(first)}", new { phone = (string?)null }, "\"1\"");

        Assert.Null((await ReadAsync(cleared))["phone_e164"]);
        Assert.Equal(HttpStatusCode.Created, (await PostCustomerAsync(admin, new { full_name = "Luis", phone = "3001112233" })).StatusCode);
    }

    [Fact]
    public async Task Patching_into_a_value_another_customer_holds_is_a_duplicate()
    {
        var admin = await CreateAdminClientAsync();
        var ana = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233", email = "ana@example.com", document_type = "CC", document_number = "1234567" });
        var luis = await CreateCustomerAsync(admin, new { full_name = "Luis" });
        var url = $"/api/v1/customers/{IdOf(luis)}";

        foreach (var body in new object[] { new { phone = "300 111 2233" }, new { email = "ANA@example.com" }, new { document_type = "CC", document_number = "1234567" } })
        {
            var response = await PatchAsync(admin, url, body, "\"1\"");
            var (status, code, problem) = await FailureAsync(response);
            Assert.Equal(HttpStatusCode.Conflict, status);
            Assert.Equal("CUSTOMER_DUPLICATE", code);
            Assert.Equal(IdOf(ana), problem["existing_id"]!.GetValue<Guid>());
        }

        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(admin, $"/api/v1/customers/{IdOf(ana)}", new { phone = "+57 300 111 2233" }, "\"1\"")).StatusCode);
        Assert.Equal("INVALID_DOCUMENT", (await FailureAsync(await PatchAsync(admin, url, new { document_type = "CC", document_number = "12" }, "\"1\""))).Item2);
    }

    [Fact]
    public async Task Updating_needs_the_update_permission_and_a_cashier_only_reads_and_creates()
    {
        var cashier = await CreateCashierClientAsync();
        var created = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana" });

        Assert.Equal(HttpStatusCode.Forbidden, (await PatchAsync(cashier.Client, $"/api/v1/customers/{IdOf(created)}", new { city = "X" }, "\"1\"")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsync($"/api/v1/customers/{IdOf(created)}/anonymize", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.Client.GetAsync($"/api/v1/customers/{IdOf(created)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync("/api/v1/customers/search?q=ana")).StatusCode);
    }

    // ----- consent ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_marketing_consent_records_the_moment_and_the_policy_version()
    {
        var cashier = await CreateCashierClientAsync();

        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Ana", marketing_opt_in = true }))).Item2);

        var before = DateTimeOffset.UtcNow.AddSeconds(-5);
        var customer = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", marketing_opt_in = true, privacy_policy_version = "2026-01" });

        Assert.True(customer["marketing_opt_in"]!.GetValue<bool>());
        Assert.Equal("2026-01", customer["privacy_policy_version"]!.GetValue<string>());
        Assert.True((customer["consent_at"]!.GetValue<DateTimeOffset>()) > before);

        var withdrawn = await PatchAsync(await CreateAdminClientAsync(), $"/api/v1/customers/{IdOf(customer)}", new { marketing_opt_in = false }, "\"1\"");
        var body = await ReadAsync(withdrawn);
        Assert.False(body["marketing_opt_in"]!.GetValue<bool>());
        Assert.Equal("2026-01", body["privacy_policy_version"]!.GetValue<string>());
    }

    // ----- anonymization and export -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Anonymizing_erases_the_personal_data_and_keeps_the_id()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateCustomerAsync(admin, new
        {
            full_name = "Ana Pérez",
            document_type = "CC",
            document_number = "1234567",
            phone = "3001112233",
            email = "ana@example.com",
            address = "Calle 1",
            city = "Cali",
            notes = "Alérgica",
            marketing_opt_in = true,
            privacy_policy_version = "v1",
            fiscal_data = new { x = 1 },
        });
        var id = IdOf(created);

        var response = await admin.PostAsync($"/api/v1/customers/{id}/anonymize", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var customer = await ReadAsync(response);
        Assert.Equal(id, IdOf(customer));
        Assert.Equal("ANONYMIZED", customer["status"]!.GetValue<string>());
        Assert.Equal("Cliente anonimizado", customer["full_name"]!.GetValue<string>());
        foreach (var field in new[] { "document_type", "document_number", "phone_e164", "email", "address", "city", "notes", "privacy_policy_version", "consent_at", "fiscal_data" })
        {
            Assert.True(customer[field] is null, field);
        }

        Assert.False(customer["marketing_opt_in"]!.GetValue<bool>());
        Assert.NotNull(customer["anonymized_at"]);
        var row = (await ScalarAsync<string>("SELECT concat_ws('|', full_name, document_number, phone_e164, email, address, city, notes, search_text) FROM customers.customers WHERE id = @i", ("i", id)))!;
        Assert.DoesNotContain("Ana", row);
        Assert.DoesNotContain("1234567", row);
        Assert.DoesNotContain("ana@", row);
        Assert.Empty((await SearchAsync(admin, "ana")));
        Assert.Empty((await SearchAsync(admin, "1234567")));
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/customers/{id}")).StatusCode);
    }

    [Fact]
    public async Task Anonymizing_frees_the_unique_values_is_idempotent_and_blocks_further_edits()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233", email = "ana@example.com", document_type = "CC", document_number = "1234567" });
        var id = IdOf(created);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{id}/anonymize", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{id}/anonymize", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await PostCustomerAsync(admin, new { full_name = "Nueva Ana", phone = "3001112233", email = "ana@example.com", document_type = "CC", document_number = "1234567" })).StatusCode);
        var current = await admin.GetAsync($"/api/v1/customers/{id}");
        Assert.Equal("INVALID_STATE", (await FailureAsync(await PatchAsync(admin, $"/api/v1/customers/{id}", new { full_name = "Back" }, current.Headers.ETag!.Tag))).Item2);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'customer.anonymized'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'customers.customer.anonymized'")));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/customers/{Guid.CreateVersion7()}/anonymize", null)).StatusCode);
    }

    [Fact]
    public async Task Anonymizing_waits_for_the_contact_locks_of_a_concurrent_offline_push_and_goes_through_once_they_are_released()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233", email = "Ana@Example.com" });
        var id = IdOf(created);
        await using var holder = new NpgsqlConnection(Fixture.ConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", holder, transaction))
        {
            hold.Parameters.AddWithValue("key", "customers:phone:+573001112233");
            await hold.ExecuteScalarAsync();
        }

        var anonymizing = admin.PostAsync($"/api/v1/customers/{id}/anonymize", null);

        Assert.NotSame(anonymizing, await Task.WhenAny(anonymizing, Task.Delay(TimeSpan.FromSeconds(1.5))));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'customer.anonymized'"));
        await transaction.CommitAsync();
        var response = await anonymizing.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ANONYMIZED", (await ReadAsync(response))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Clearing_the_phone_waits_for_the_lock_of_the_old_phone_held_by_a_concurrent_offline_push()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233" });
        var url = $"/api/v1/customers/{IdOf(created)}";
        await using var holder = new NpgsqlConnection(Fixture.ConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", holder, transaction))
        {
            hold.Parameters.AddWithValue("key", "customers:phone:+573001112233");
            await hold.ExecuteScalarAsync();
        }

        var patching = PatchAsync(admin, url, new { phone = (string?)null }, "\"1\"");

        await WaitForAdvisoryLockWaitersAsync(1);
        Assert.False(patching.IsCompleted);
        await transaction.CommitAsync();
        var response = await patching.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await ReadAsync(response))["phone_e164"]);
    }

    [Fact]
    public async Task Anonymizing_a_customer_with_no_contact_does_not_wait_for_the_lock_of_an_unrelated_phone()
    {
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await CreateCustomerAsync(admin, new { full_name = "Ana" }));
        await using var holder = new NpgsqlConnection(Fixture.ConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", holder, transaction))
        {
            hold.Parameters.AddWithValue("key", "customers:phone:+573001112233");
            await hold.ExecuteScalarAsync();
        }

        var response = await admin.PostAsync($"/api/v1/customers/{id}/anonymize", null).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Anonymizing_is_a_sensitive_action_that_a_supervisor_cannot_do_without_an_override()
    {
        var admin = await CreateAdminClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana" });

        var refused = await supervisor.PostAsync($"/api/v1/customers/{IdOf(created)}/anonymize", null);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("ACTIVE", (await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @i", ("i", IdOf(created)))));
    }

    [Fact]
    public async Task The_export_returns_the_data_held_about_the_customer()
    {
        var cashier = await CreateCashierClientAsync();
        var created = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana Pérez", phone = "3001112233", email = "ana@example.com", marketing_opt_in = true, privacy_policy_version = "v1", notes = "Nota" });

        var response = await cashier.Client.GetAsync($"/api/v1/customers/{IdOf(created)}/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var export = await ReadAsync(response);
        Assert.NotNull(export["exported_at"]);
        var customer = export["customer"]!;
        Assert.Equal("Ana Pérez", customer["full_name"]!.GetValue<string>());
        Assert.Equal("+573001112233", customer["phone_e164"]!.GetValue<string>());
        Assert.Equal("ana@example.com", customer["email"]!.GetValue<string>());
        Assert.True(customer["marketing_opt_in"]!.GetValue<bool>());
        Assert.Equal("v1", customer["privacy_policy_version"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.Client.GetAsync($"/api/v1/customers/{Guid.CreateVersion7()}/export")).StatusCode);
    }

    [Fact]
    public async Task Pluggable_document_validators_win_by_priority()
    {
        await CompleteSetupAsync();

        var validators = Services.GetServices<ICustomerDocumentValidator>().ToList();

        Assert.True(validators.Count >= 2);
        Assert.Equal(100, validators.Where(validator => validator.AppliesTo("CO")).OrderByDescending(validator => validator.Priority).First().Priority);
        Assert.Equal(0, validators.Where(validator => validator.AppliesTo("MX")).OrderByDescending(validator => validator.Priority).First().Priority);
        Assert.Equal("ABC-123", validators.First(validator => validator.Priority == 0).Validate("MX", "RFC", "abc-123").Value);
    }
}
