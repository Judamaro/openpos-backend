// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Customers.Contracts;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-01: quick customers, normalization, duplicates, the system customer, consent, anonymization and export.</summary>
public sealed class CustomerTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    private async Task<HttpResponseMessage> PostCustomerAsync(HttpClient client, object body) => await client.PostAsJsonAsync("/api/v1/customers", body, Json);

    private async Task<JsonNode> CreateCustomerAsync(HttpClient client, object body)
    {
        var response = await PostCustomerAsync(client, body);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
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
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return [.. (await ReadAsync(response))["data"]!.AsArray().Select(n => n!)];
    }

    // ----- creating -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_quick_customer_only_needs_a_name()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await PostCustomerAsync(cashier.Client, new { full_name = "Ana Pérez" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.ETag!.Tag.ShouldBe("\"1\"");
        response.Headers.Location!.ToString().ShouldStartWith("/api/v1/customers/");
        var customer = await ReadAsync(response);
        customer["full_name"]!.GetValue<string>().ShouldBe("Ana Pérez");
        customer["type"]!.GetValue<string>().ShouldBe("PERSON");
        customer["is_system"]!.GetValue<bool>().ShouldBeFalse();
        customer["status"]!.GetValue<string>().ShouldBe("ACTIVE");
        customer["marketing_opt_in"]!.GetValue<bool>().ShouldBeFalse();
        customer["document_number"].ShouldBeNull();
        customer["phone_e164"].ShouldBeNull();

        var fetched = await cashier.Client.GetAsync($"/api/v1/customers/{IdOf(customer)}");
        fetched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(fetched))["full_name"]!.GetValue<string>().ShouldBe("Ana Pérez");
        (await cashier.Client.GetAsync($"/api/v1/customers/{Guid.CreateVersion7()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_name_is_required()
    {
        var cashier = await CreateCashierClientAsync();

        (await PostCustomerAsync(cashier.Client, new { })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostCustomerAsync(cashier.Client, new { full_name = "  " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_phone_is_normalized_to_E164_and_the_email_to_lower_case()
    {
        var cashier = await CreateCashierClientAsync();

        var customer = await CreateCustomerAsync(cashier.Client, new { full_name = "Luis", phone = "(300) 123-4567", email = "  Luis.Gomez@Example.COM " });

        customer["phone_e164"]!.GetValue<string>().ShouldBe("+573001234567");
        customer["email"]!.GetValue<string>().ShouldBe("luis.gomez@example.com");
        (await PostCustomerAsync(cashier.Client, new { full_name = "X", phone = "abc" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostCustomerAsync(cashier.Client, new { full_name = "X", email = "not-an-email" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var foreign = await CreateCustomerAsync(cashier.Client, new { full_name = "Foreign", phone = "+1 415 555 2671" });
        foreign["phone_e164"]!.GetValue<string>().ShouldBe("+14155552671");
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

        customer["type"]!.GetValue<string>().ShouldBe("COMPANY");
        customer["document_type"]!.GetValue<string>().ShouldBe("NIT");
        customer["document_number"]!.GetValue<string>().ShouldBe("800197268-4");
        customer["city"]!.GetValue<string>().ShouldBe("Medellín");
        customer["fiscal_data"]!["responsibilities"]![1]!.GetValue<string>().ShouldBe("O-15");
        (await PostCustomerAsync(cashier.Client, new { full_name = "X", fiscal_data = new[] { 1, 2 } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_client_can_choose_the_id_but_not_reuse_one()
    {
        var cashier = await CreateCashierClientAsync();
        var id = Guid.CreateVersion7();

        var created = await CreateCustomerAsync(cashier.Client, new { id, full_name = "Offline" });
        var again = await PostCustomerAsync(cashier.Client, new { id, full_name = "Offline 2" });

        IdOf(created).ShouldBe(id);
        again.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Creating_publishes_the_event_without_extra_personal_data_and_is_audited()
    {
        var cashier = await CreateCashierClientAsync();

        await CreateCustomerAsync(cashier.Client, new { full_name = "Ana Pérez", phone = "3001234567", email = "ana@example.com" });

        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'customer.created'")).ShouldBe(1);
        var payload = (await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'customer.created'"))!;
        payload.ShouldNotContain("ana@example.com");
        payload.ShouldNotContain("3001234567");
        var audit = (await ScalarAsync<string>("SELECT coalesce(after::text, '') FROM platform.audit_log WHERE action = 'customers.customer.created'"))!;
        audit.ShouldNotContain("Ana");
        audit.ShouldNotContain("ana@example.com");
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

        status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        code.ShouldBe("INVALID_DOCUMENT");
        body["detail"]!.GetValue<string>().ShouldContain(detailFragment);
    }

    [Fact]
    public async Task A_document_type_and_number_go_together()
    {
        var cashier = await CreateCashierClientAsync();

        (await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "X", document_type = "CC" }))).Code.ShouldBe("INVALID_DOCUMENT");
        (await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "X", document_number = "123456" }))).Code.ShouldBe("INVALID_DOCUMENT");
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

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await ReadAsync(response))["document_number"]!.GetValue<string>().ShouldBe(expected);
    }

    // ----- duplicates ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_same_document_is_a_duplicate_and_names_the_existing_customer()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", document_type = "CC", document_number = "1.234.567" });

        var (status, code, body) = await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Otra Ana", document_type = "CC", document_number = "1234567" }));

        status.ShouldBe(HttpStatusCode.Conflict);
        code.ShouldBe("CUSTOMER_DUPLICATE");
        body["existing_id"]!.GetValue<Guid>().ShouldBe(IdOf(first));
        body["field"]!.GetValue<string>().ShouldBe("document");
        var otherType = await PostCustomerAsync(cashier.Client, new { full_name = "Ce", document_type = "CE", document_number = "1234567" });
        otherType.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_same_phone_in_another_format_is_a_duplicate()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", phone = "300 123 4567" });

        foreach (var phone in new[] { "+57 300 123 4567", "3001234567", "(300)123-4567" })
        {
            var (status, code, body) = await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Otra", phone }));
            status.ShouldBe(HttpStatusCode.Conflict);
            code.ShouldBe("CUSTOMER_DUPLICATE");
            body["existing_id"]!.GetValue<Guid>().ShouldBe(IdOf(first));
            body["field"]!.GetValue<string>().ShouldBe("phone");
        }
    }

    [Fact]
    public async Task The_same_email_in_another_case_is_a_duplicate()
    {
        var cashier = await CreateCashierClientAsync();
        var first = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", email = "ana@example.com" });

        var (status, code, body) = await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Otra", email = "ANA@Example.com" }));

        status.ShouldBe(HttpStatusCode.Conflict);
        code.ShouldBe("CUSTOMER_DUPLICATE");
        body["existing_id"]!.GetValue<Guid>().ShouldBe(IdOf(first));
        body["field"]!.GetValue<string>().ShouldBe("email");
    }

    [Fact]
    public async Task Simultaneous_creations_of_the_same_customer_leave_one_row()
    {
        var cashier = await CreateCashierClientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => PostCustomerAsync(cashier.Client, new { full_name = $"Racer {i}", phone = "3109998877", email = "racer@example.com" })));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        var losers = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
        losers.Count.ShouldBe(7);
        var winner = IdOf(await ReadAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Created)));
        foreach (var loser in losers)
        {
            var body = await ReadAsync(loser);
            body["code"]!.GetValue<string>().ShouldBe("CUSTOMER_DUPLICATE");
            body["existing_id"]!.GetValue<Guid>().ShouldBe(winner);
        }

        (await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE NOT is_system")).ShouldBe(1);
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
            var ex = await Should.ThrowAsync<PostgresException>(() => Insert(column, value));
            ex.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation, column);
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
            found.Select(IdOf).ShouldContain(IdOf(jose), $"query '{query}'");
            found.Length.ShouldBe(1, $"query '{query}'");
        }

        (await SearchAsync(cashier.Client, "gomez")).Single()["full_name"]!.GetValue<string>().ShouldBe("María Gómez");
        (await SearchAsync(cashier.Client, "zzzz")).ShouldBeEmpty();
        (await SearchAsync(cashier.Client, "  ")).ShouldBeEmpty();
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

        found.Select(c => c["full_name"]!.GetValue<string>()).ToArray().ShouldBe(["Carlos 1", "Carlos 2", "Carlos 3"]);
        (await SearchAsync(cashier.Client, "carlos")).Length.ShouldBe(5);
        var system = (await SearchAsync(cashier.Client, "consumidor")).Single();
        IdOf(system).ShouldBe(CustomerIds.ConsumidorFinal);
        system["is_system"]!.GetValue<bool>().ShouldBeTrue();
        (await SearchAsync(cashier.Client, "carlos", limit: 1000)).Length.ShouldBe(5);
    }

    [Fact]
    public async Task Search_treats_wildcards_literally()
    {
        var cashier = await CreateCashierClientAsync();
        await CreateCustomerAsync(cashier.Client, new { full_name = "Ana 100% Real" });
        await CreateCustomerAsync(cashier.Client, new { full_name = "Ana Otra" });

        (await SearchAsync(cashier.Client, "100%")).Length.ShouldBe(1);
        (await SearchAsync(cashier.Client, "%")).Length.ShouldBe(1);
        (await SearchAsync(cashier.Client, "a_a")).ShouldBeEmpty();
    }

    // ----- the system customer ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Consumidor_final_exists_with_a_well_known_id_and_cannot_be_changed_or_anonymized()
    {
        var admin = await CreateAdminClientAsync();
        var url = $"/api/v1/customers/{CustomerIds.ConsumidorFinal}";

        var response = await admin.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var system = await ReadAsync(response);
        system["full_name"]!.GetValue<string>().ShouldBe("Consumidor final");
        system["is_system"]!.GetValue<bool>().ShouldBeTrue();

        var patch = await PatchAsync(admin, url, new { full_name = "Otro" }, response.Headers.ETag!.Tag);
        patch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await FailureAsync(patch)).Item2.ShouldBe("SYSTEM_CUSTOMER_IMMUTABLE");
        var anonymize = await admin.PostAsync(url + "/anonymize", null);
        (await FailureAsync(anonymize)).Item2.ShouldBe("SYSTEM_CUSTOMER_IMMUTABLE");
        (await ScalarAsync<string>("SELECT full_name FROM customers.customers WHERE id = @i", ("i", CustomerIds.ConsumidorFinal))).ShouldBe("Consumidor final");
    }

    [Fact]
    public async Task The_customer_directory_contract_resolves_customers_for_sales()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var ana = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", document_type = "CC", document_number = "1234567" });
        var gone = await CreateCustomerAsync(cashier.Client, new { full_name = "Gone" });
        (await admin.PostAsync($"/api/v1/customers/{IdOf(gone)}/anonymize", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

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

        result.Item1!.IsSystem.ShouldBeTrue();
        result.Item1.DisplayName.ShouldBe("Consumidor final");
        result.Item2!.DocumentNumber.ShouldBe("1234567");
        result.Item2.IsAnonymized.ShouldBeFalse();
        result.Item3!.IsAnonymized.ShouldBeTrue();
        result.Item3.DisplayName.ShouldBe("Cliente anonimizado");
        result.Item4.ShouldBeNull();
        result.Item5.Count.ShouldBe(2);
    }

    // ----- updating -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Patching_needs_if_match_and_changes_only_what_is_sent()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233", email = "ana@example.com", city = "Cali" });
        var url = $"/api/v1/customers/{IdOf(created)}";

        (await SendRawAsync(admin, HttpMethod.Patch, url, new { city = "Bogotá" })).StatusCode.ShouldBe((HttpStatusCode)428);
        (await PatchAsync(admin, url, new { city = "Bogotá" }, "\"7\"")).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        var patched = await PatchAsync(admin, url, new { city = "Bogotá", notes = "VIP" }, "\"1\"");
        patched.StatusCode.ShouldBe(HttpStatusCode.OK);
        patched.Headers.ETag!.Tag.ShouldBe("\"2\"");
        var body = await ReadAsync(patched);
        body["city"]!.GetValue<string>().ShouldBe("Bogotá");
        body["notes"]!.GetValue<string>().ShouldBe("VIP");
        body["phone_e164"]!.GetValue<string>().ShouldBe("+573001112233");
        body["version"]!.GetValue<int>().ShouldBe(2);

        var noop = await PatchAsync(admin, url, new { city = "Bogotá" }, "\"2\"");
        noop.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(noop))["version"]!.GetValue<int>().ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'customer.updated'")).ShouldBe(1);
    }

    [Fact]
    public async Task A_field_sent_as_null_is_cleared_and_its_unique_value_is_released()
    {
        var admin = await CreateAdminClientAsync();
        var first = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233" });

        var cleared = await PatchAsync(admin, $"/api/v1/customers/{IdOf(first)}", new { phone = (string?)null }, "\"1\"");

        (await ReadAsync(cleared))["phone_e164"].ShouldBeNull();
        (await PostCustomerAsync(admin, new { full_name = "Luis", phone = "3001112233" })).StatusCode.ShouldBe(HttpStatusCode.Created);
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
            status.ShouldBe(HttpStatusCode.Conflict);
            code.ShouldBe("CUSTOMER_DUPLICATE");
            problem["existing_id"]!.GetValue<Guid>().ShouldBe(IdOf(ana));
        }

        (await PatchAsync(admin, $"/api/v1/customers/{IdOf(ana)}", new { phone = "+57 300 111 2233" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await FailureAsync(await PatchAsync(admin, url, new { document_type = "CC", document_number = "12" }, "\"1\""))).Item2.ShouldBe("INVALID_DOCUMENT");
    }

    [Fact]
    public async Task Updating_needs_the_update_permission_and_a_cashier_only_reads_and_creates()
    {
        var cashier = await CreateCashierClientAsync();
        var created = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana" });

        (await PatchAsync(cashier.Client, $"/api/v1/customers/{IdOf(created)}", new { city = "X" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.Client.PostAsync($"/api/v1/customers/{IdOf(created)}/anonymize", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.Client.GetAsync($"/api/v1/customers/{IdOf(created)}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Client.GetAsync("/api/v1/customers/search?q=ana")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ----- consent ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_marketing_consent_records_the_moment_and_the_policy_version()
    {
        var cashier = await CreateCashierClientAsync();

        (await FailureAsync(await PostCustomerAsync(cashier.Client, new { full_name = "Ana", marketing_opt_in = true }))).Item2.ShouldBe("VALIDATION_FAILED");

        var before = DateTimeOffset.UtcNow.AddSeconds(-5);
        var customer = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana", marketing_opt_in = true, privacy_policy_version = "2026-01" });

        customer["marketing_opt_in"]!.GetValue<bool>().ShouldBeTrue();
        customer["privacy_policy_version"]!.GetValue<string>().ShouldBe("2026-01");
        customer["consent_at"]!.GetValue<DateTimeOffset>().ShouldBeGreaterThan(before);

        var withdrawn = await PatchAsync(await CreateAdminClientAsync(), $"/api/v1/customers/{IdOf(customer)}", new { marketing_opt_in = false }, "\"1\"");
        var body = await ReadAsync(withdrawn);
        body["marketing_opt_in"]!.GetValue<bool>().ShouldBeFalse();
        body["privacy_policy_version"]!.GetValue<string>().ShouldBe("2026-01");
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

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var customer = await ReadAsync(response);
        IdOf(customer).ShouldBe(id);
        customer["status"]!.GetValue<string>().ShouldBe("ANONYMIZED");
        customer["full_name"]!.GetValue<string>().ShouldBe("Cliente anonimizado");
        foreach (var field in new[] { "document_type", "document_number", "phone_e164", "email", "address", "city", "notes", "privacy_policy_version", "consent_at", "fiscal_data" })
        {
            customer[field].ShouldBeNull(field);
        }

        customer["marketing_opt_in"]!.GetValue<bool>().ShouldBeFalse();
        customer["anonymized_at"].ShouldNotBeNull();
        var row = (await ScalarAsync<string>("SELECT concat_ws('|', full_name, document_number, phone_e164, email, address, city, notes, search_text) FROM customers.customers WHERE id = @i", ("i", id)))!;
        row.ShouldNotContain("Ana");
        row.ShouldNotContain("1234567");
        row.ShouldNotContain("ana@");
        (await SearchAsync(admin, "ana")).ShouldBeEmpty();
        (await SearchAsync(admin, "1234567")).ShouldBeEmpty();
        (await admin.GetAsync($"/api/v1/customers/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Anonymizing_frees_the_unique_values_is_idempotent_and_blocks_further_edits()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana", phone = "3001112233", email = "ana@example.com", document_type = "CC", document_number = "1234567" });
        var id = IdOf(created);

        (await admin.PostAsync($"/api/v1/customers/{id}/anonymize", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"/api/v1/customers/{id}/anonymize", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await PostCustomerAsync(admin, new { full_name = "Nueva Ana", phone = "3001112233", email = "ana@example.com", document_type = "CC", document_number = "1234567" })).StatusCode.ShouldBe(HttpStatusCode.Created);
        var current = await admin.GetAsync($"/api/v1/customers/{id}");
        (await FailureAsync(await PatchAsync(admin, $"/api/v1/customers/{id}", new { full_name = "Back" }, current.Headers.ETag!.Tag))).Item2.ShouldBe("INVALID_STATE");
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'customer.anonymized'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'customers.customer.anonymized'")).ShouldBe(1);
        (await admin.PostAsync($"/api/v1/customers/{Guid.CreateVersion7()}/anonymize", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Anonymizing_is_a_sensitive_action_that_a_supervisor_cannot_do_without_an_override()
    {
        var admin = await CreateAdminClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();
        var created = await CreateCustomerAsync(admin, new { full_name = "Ana" });

        var refused = await supervisor.PostAsync($"/api/v1/customers/{IdOf(created)}/anonymize", null);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @i", ("i", IdOf(created)))).ShouldBe("ACTIVE");
    }

    [Fact]
    public async Task The_export_returns_the_data_held_about_the_customer()
    {
        var cashier = await CreateCashierClientAsync();
        var created = await CreateCustomerAsync(cashier.Client, new { full_name = "Ana Pérez", phone = "3001112233", email = "ana@example.com", marketing_opt_in = true, privacy_policy_version = "v1", notes = "Nota" });

        var response = await cashier.Client.GetAsync($"/api/v1/customers/{IdOf(created)}/export");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var export = await ReadAsync(response);
        export["exported_at"].ShouldNotBeNull();
        var customer = export["customer"]!;
        customer["full_name"]!.GetValue<string>().ShouldBe("Ana Pérez");
        customer["phone_e164"]!.GetValue<string>().ShouldBe("+573001112233");
        customer["email"]!.GetValue<string>().ShouldBe("ana@example.com");
        customer["marketing_opt_in"]!.GetValue<bool>().ShouldBeTrue();
        customer["privacy_policy_version"]!.GetValue<string>().ShouldBe("v1");
        (await cashier.Client.GetAsync($"/api/v1/customers/{Guid.CreateVersion7()}/export")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Pluggable_document_validators_win_by_priority()
    {
        await CompleteSetupAsync();

        var validators = Services.GetServices<ICustomerDocumentValidator>().ToList();

        validators.Count.ShouldBeGreaterThanOrEqualTo(2);
        validators.Where(v => v.AppliesTo("CO")).OrderByDescending(v => v.Priority).First().Priority.ShouldBe(100);
        validators.Where(v => v.AppliesTo("MX")).OrderByDescending(v => v.Priority).First().Priority.ShouldBe(0);
        validators.First(v => v.Priority == 0).Validate("MX", "RFC", "abc-123").Value.ShouldBe("ABC-123");
    }
}
