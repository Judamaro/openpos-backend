// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>OFF-03: the conflict inbox, its resolutions (including the customer merge) and the overdue alert of the dashboard.</summary>
public sealed class SyncConflictTests(OpenPosFixture fixture) : SyncTestBase(fixture)
{
    private static readonly Guid ConsumidorFinal = Guid.Parse("01930000-0000-7000-8000-00000000c001");

    private async Task<HttpResponseMessage> ResolveAsync(HttpClient client, Guid id, object body, string? ifMatch = null)
    {
        var tag = ifMatch ?? (await client.GetAsync($"/api/v1/sync/conflicts/{id}")).Headers.ETag?.Tag;
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sync/conflicts/{id}/resolve") { Content = JsonContent.Create(body, options: Json) };
        if (tag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", tag);
        }

        return await client.SendAsync(request);
    }

    private static object Resolution(string resolution, string? note = "revisado", Guid? target = null) => new { resolution, merge_target_id = target, note };

    private async Task<Guid> MissingCustomerConflictAsync(Rig rig, Guid? saleId = null)
    {
        var response = await PushAsync(rig, SimpleSaleOp(rig, OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "OFF-C-" + Guid.NewGuid().ToString("N")[..6], saleId: saleId ?? Guid.NewGuid(), customerId: Guid.NewGuid()));
        Assert.Equal("CONFLICT", StatusOf(response, 0));
        return response["results"]![0]!["conflict_id"]!.GetValue<Guid>();
    }

    /// <summary>An existing customer with a phone, and a customer created offline that shares it: the CUSTOMER_DUPLICATE conflict.</summary>
    private async Task<(Guid Existing, Guid Offline, Guid ConflictId)> DuplicateAsync(Rig rig, string phone = "+573001112233")
    {
        var created = await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Dueña del teléfono", phone }, Json);
        var existing = IdOf(await OkAsync(created, HttpStatusCode.Created));
        var offline = Guid.NewGuid();
        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-3)), "customer.created_offline", new { customer = new { id = offline, name = "Duplicada", phone, document_type = "CC", document_number = "9" + Random.Shared.Next(100000, 999999) } }));
        Assert.Equal("CONFLICT", StatusOf(response, 0));
        return (existing, offline, response["results"]![0]!["conflict_id"]!.GetValue<Guid>());
    }

    // ----- list and read (RN-7) -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_inbox_lists_filters_and_pages_the_conflicts_and_reads_one_with_its_etag()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var first = await MissingCustomerConflictAsync(rig);
        var second = await MissingCustomerConflictAsync(rig);
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET kind = 'COUPON_OVERUSE' WHERE id = @id", ("id", second));

        var all = await OkAsync(await GetAsync(admin, "/api/v1/sync/conflicts?status=OPEN"));
        var byKind = await OkAsync(await GetAsync(admin, "/api/v1/sync/conflicts?kind=COUPON_OVERUSE"));
        var byTerminal = await OkAsync(await GetAsync(admin, $"/api/v1/sync/conflicts?terminal_id={rig.TerminalId}"));
        var otherTerminal = await OkAsync(await GetAsync(admin, $"/api/v1/sync/conflicts?terminal_id={Guid.NewGuid()}"));
        var firstPage = await OkAsync(await GetAsync(admin, "/api/v1/sync/conflicts?limit=1"));
        var secondPage = await OkAsync(await GetAsync(admin, $"/api/v1/sync/conflicts?limit=1&cursor={Uri.EscapeDataString(firstPage["next_cursor"]!.GetValue<string>())}"));

        Assert.Equal(2, all["data"]!.AsArray().Count);
        Assert.Equal(second, byKind["data"]![0]!["id"]!.GetValue<Guid>());
        Assert.Single(byKind["data"]!.AsArray());
        Assert.Equal(2, byTerminal["data"]!.AsArray().Count);
        Assert.Empty(otherTerminal["data"]!.AsArray());
        Assert.Equal(second, firstPage["data"]![0]!["id"]!.GetValue<Guid>());
        Assert.Equal(first, secondPage["data"]![0]!["id"]!.GetValue<Guid>());
        Assert.Null(secondPage["next_cursor"]);

        var detail = await GetAsync(admin, $"/api/v1/sync/conflicts/{first}");
        var item = await OkAsync(detail);
        Assert.NotNull(detail.Headers.ETag);
        Assert.Equal("CUSTOMER_MISSING", item["kind"]!.GetValue<string>());
        Assert.Equal("OPEN", item["status"]!.GetValue<string>());
        Assert.False(item["overdue"]!.GetValue<bool>());
        Assert.Equal(rig.TerminalId, item["terminal_id"]!.GetValue<Guid>());
        Assert.NotNull(item["client_version"]!["customer_id"]);
        Assert.True(item["server_version"]!.AsObject().ContainsKey("customer"));
        Assert.Null(item["server_version"]!["customer"]);
    }

    [Fact]
    public async Task The_inbox_rejects_an_unknown_filter_and_an_unknown_conflict_is_not_found()
    {
        var admin = await CreateAdminClientAsync();

        var badStatus = await GetAsync(admin, "/api/v1/sync/conflicts?status=PENDING");
        var badKind = await GetAsync(admin, "/api/v1/sync/conflicts?kind=NOPE");
        var missing = await GetAsync(admin, $"/api/v1/sync/conflicts/{Guid.NewGuid()}");
        var missingResolve = await ResolveAsync(admin, Guid.NewGuid(), Resolution("DISCARD"), "\"0\"");

        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingResolve.StatusCode);
    }

    [Fact]
    public async Task Without_the_permission_the_inbox_is_forbidden()
    {
        var rig = await NewRigAsync();
        var conflict = await MissingCustomerConflictAsync(rig);
        var cashier = rig.Cashier.Client;

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/v1/sync/conflicts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/v1/sync/conflicts/{conflict}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ResolveAsync(cashier, conflict, Resolution("DISCARD"), "\"1\"")).StatusCode);
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
    }

    // ----- resolve: the conflicts that only close (RN-4) ----------------------------------------------------------------------

    [Fact]
    public async Task Keeping_the_client_closes_the_conflict_and_audits_and_publishes_it_and_the_sale_stays_as_it_was()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var saleId = Guid.NewGuid();
        var conflict = await MissingCustomerConflictAsync(rig, saleId);

        var response = await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT", "El cliente no se registró"));
        var item = await OkAsync(response);

        Assert.Equal("RESOLVED", item["status"]!.GetValue<string>());
        Assert.Equal("KEEP_CLIENT", item["resolution"]!.GetValue<string>());
        Assert.Equal("El cliente no se registró", item["note"]!.GetValue<string>());
        Assert.NotNull(item["resolved_at"]);
        Assert.Equal(ConsumidorFinal, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal(1, await AuditCountAsync("sync.conflict.resolved"));
        var audit = JsonNode.Parse((await ScalarAsync<string>("SELECT before::text FROM platform.audit_log WHERE action = 'sync.conflict.resolved'"))!)!;
        Assert.Equal("OPEN", audit["status"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("sync.conflict_resolved"));
        Assert.Equal(1, await CountAsync("sync.sync_conflicts", "status = 'RESOLVED'"));
    }

    [Fact]
    public async Task Discarding_closes_the_conflict_and_a_resolved_one_cannot_be_resolved_again()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var conflict = await MissingCustomerConflictAsync(rig);

        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(admin, conflict, Resolution("DISCARD"))).StatusCode);
        var again = await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT"));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("CONFLICT_ALREADY_RESOLVED", await CodeOf(again));
        Assert.Equal("DISCARD", await ScalarAsync<string>("SELECT resolution FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
        Assert.Equal(1, await AuditCountAsync("sync.conflict.resolved"));
    }

    [Fact]
    public async Task A_resolution_the_kind_does_not_accept_and_a_missing_or_long_note_are_unprocessable_and_change_nothing()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var conflict = await MissingCustomerConflictAsync(rig);

        var merge = await ResolveAsync(admin, conflict, Resolution("MERGE"));
        var keepServer = await ResolveAsync(admin, conflict, Resolution("KEEP_SERVER"));
        var noNote = await ResolveAsync(admin, conflict, Resolution("DISCARD", " "));
        var longNote = await ResolveAsync(admin, conflict, Resolution("DISCARD", new string('x', 501)));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "RESOLUTION_NOT_ALLOWED"), (merge.StatusCode, await CodeOf(merge)));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "RESOLUTION_NOT_ALLOWED"), (keepServer.StatusCode, await CodeOf(keepServer)));
        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longNote.StatusCode);
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
    }

    [Fact]
    public async Task Resolving_requires_the_current_version_in_if_match()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var conflict = await MissingCustomerConflictAsync(rig);
        var current = (await admin.GetAsync($"/api/v1/sync/conflicts/{conflict}")).Headers.ETag!.Tag;
        var withoutHeader = await admin.PostAsJsonAsync($"/api/v1/sync/conflicts/{conflict}/resolve", Resolution("DISCARD"), Json);

        var stale = await ResolveAsync(admin, conflict, Resolution("DISCARD"), "\"999\"");

        Assert.Equal((HttpStatusCode)428, withoutHeader.StatusCode);
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeOf(stale)));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(admin, conflict, Resolution("DISCARD"), current)).StatusCode);
    }

    // ----- resolve: CUSTOMER_DUPLICATE (RN-4) ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_merge_needs_customers_update_whether_the_caller_chose_the_target_or_took_the_default()
    {
        var rig = await NewRigAsync();
        var resolverOnly = CreateAuthenticatedClient(PermissionCodes.SyncConflictsResolve);
        var (existing, offline, conflict) = await DuplicateAsync(rig, "+573001110031");

        // Either target receives the contact of the duplicate and its later erasure: a customer edit. The default one only holds a phone the terminal typed.
        var chosen = await ResolveAsync(resolverOnly, conflict, Resolution("MERGE", "Es la misma persona", existing));
        var byDefault = await ResolveAsync(resolverOnly, conflict, Resolution("MERGE", "Es la misma persona"));
        Assert.Equal(HttpStatusCode.Forbidden, chosen.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byDefault.StatusCode);
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
        Assert.Equal("ACTIVE", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));

        var resolver = CreateAuthenticatedClient(PermissionCodes.SyncConflictsResolve, PermissionCodes.CustomersUpdate);
        await OkAsync(await ResolveAsync(resolver, conflict, Resolution("MERGE", "Es la misma persona")));
        Assert.Equal("ARCHIVED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
    }

    [Fact]
    public async Task A_merge_moves_the_sales_to_the_existing_customer_archives_the_duplicate_and_a_later_push_resolves_through_the_alias()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig);
        var saleId = Guid.NewGuid();
        await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-2)), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-D-1", [SaleLine(rig.Product, 1000m, 1m)], 1000m, customerId: offline)));
        Assert.Equal(offline, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));

        var response = await ResolveAsync(admin, conflict, Resolution("MERGE", "Es la misma persona"));
        var item = await OkAsync(response);

        Assert.Equal("MERGE", item["resolution"]!.GetValue<string>());
        Assert.Equal(existing, item["merge_target_id"]!.GetValue<Guid>());
        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", saleId)));
        Assert.Equal("ARCHIVED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", offline)));
        Assert.Equal(1, await AuditCountAsync("customers.customer.merged"));

        var later = Guid.NewGuid();
        var pushed = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-1)), "sale.completed_offline", SaleDoc(rig, later, "OFF-D-2", [SaleLine(rig.Product, 1000m, 1m)], 1000m, customerId: offline)));
        Assert.Equal("APPLIED", StatusOf(pushed, 0));
        Assert.Equal(existing, await ScalarAsync<Guid>("SELECT customer_id FROM sales.sales WHERE id = @id", ("id", later)));
    }

    [Fact]
    public async Task A_merge_into_a_chosen_customer_uses_it_and_an_unknown_target_is_not_allowed()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, offline, conflict) = await DuplicateAsync(rig);
        var other = IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Otra persona" }, Json), HttpStatusCode.Created));

        var unknown = await ResolveAsync(admin, conflict, Resolution("MERGE", "x", Guid.NewGuid()));
        Assert.Equal((HttpStatusCode.Conflict, "MERGE_NOT_ALLOWED"), (unknown.StatusCode, await CodeOf(unknown)));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));

        var item = await OkAsync(await ResolveAsync(admin, conflict, Resolution("MERGE", "x", other)));

        Assert.Equal(other, item["merge_target_id"]!.GetValue<Guid>());
        Assert.Equal(other, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", offline)));
    }

    [Fact]
    public async Task A_merge_is_refused_when_the_duplicate_has_loyalty_points_and_everything_rolls_back()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, offline, conflict) = await DuplicateAsync(rig);
        await ExecuteSqlAsync(
            "INSERT INTO customers.customer_loyalty_entries (id, customer_id, type, points, balance_after, created_at, updated_at) VALUES (@id, @c, 'ADJUSTMENT', 50, 50, now(), now())",
            ("id", Guid.NewGuid()),
            ("c", offline));

        var response = await ResolveAsync(admin, conflict, Resolution("MERGE"));

        Assert.Equal((HttpStatusCode.Conflict, "MERGE_NOT_ALLOWED"), (response.StatusCode, await CodeOf(response)));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
        Assert.Equal("ACTIVE", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(0, await CountAsync("sync.sync_id_aliases"));
        Assert.Equal(0, await OutboxCountAsync("sync.conflict_resolved"));
    }

    [Fact]
    public async Task Keeping_the_client_gives_the_customer_the_phone_when_it_is_free_and_fails_with_phone_taken_when_it_is_not()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig);

        var taken = await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT"));
        Assert.Equal((HttpStatusCode.Conflict, "PHONE_TAKEN"), (taken.StatusCode, await CodeOf(taken)));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
        Assert.Null(await ScalarAsync<string?>("SELECT phone_e164 FROM customers.customers WHERE id = @id", ("id", offline)));

        await ExecuteSqlAsync("UPDATE customers.customers SET phone_e164 = NULL WHERE id = @id", ("id", existing));
        var item = await OkAsync(await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT")));

        Assert.Equal("RESOLVED", item["status"]!.GetValue<string>());
        Assert.Equal("+573001112233", await ScalarAsync<string>("SELECT phone_e164 FROM customers.customers WHERE id = @id", ("id", offline)));
    }

    [Fact]
    public async Task Keeping_the_server_leaves_the_customer_without_the_phone()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig);

        var item = await OkAsync(await ResolveAsync(admin, conflict, Resolution("KEEP_SERVER", "Se queda con el existente")));

        Assert.Equal("KEEP_SERVER", item["resolution"]!.GetValue<string>());
        Assert.Null(await ScalarAsync<string?>("SELECT phone_e164 FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal("+573001112233", await ScalarAsync<string>("SELECT phone_e164 FROM customers.customers WHERE id = @id", ("id", existing)));
        Assert.Equal("ACTIVE", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
    }

    // ----- personal data (ADR 0017 section 13) -----------------------------------------------------------------------------------

    private static readonly string[] PersonalFields = ["name", "document_type", "document_number", "phone", "email"];

    private Task ProcessOutboxAsync() => WithScopeAsync(sp => sp.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync());

    private Task RunRetentionJobAsync() => WithScopeAsync(sp => sp.GetServices<IScheduledJob>().Single(job => job.Name == "sync.conflict-pii-retention").ExecuteAsync(CancellationToken.None));

    private async Task<JsonNode> ConflictAsync(HttpClient admin, Guid id) => await OkAsync(await admin.GetAsync($"/api/v1/sync/conflicts/{id}"));

    private static void AssertRedacted(JsonNode conflict, Guid entityId)
    {
        Assert.NotNull(conflict["pii_redacted_at"]);
        var client = conflict["client_version"]!.AsObject();
        Assert.Equal(entityId, client["id"]!.GetValue<Guid>());
        foreach (var field in PersonalFields)
        {
            Assert.True(client.ContainsKey(field), field);
            Assert.Null(client[field]);
        }
    }

    private static void AssertIntact(JsonNode conflict)
    {
        Assert.Null(conflict["pii_redacted_at"]);
        Assert.NotNull(conflict["client_version"]!["name"]);
        Assert.NotNull(conflict["client_version"]!["phone"]);
    }

    [Fact]
    public async Task Anonymizing_a_customer_redacts_its_open_and_resolved_conflicts_by_entity_and_by_owner_and_leaves_the_others()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, offlineOpen, byEntity) = await DuplicateAsync(rig, "+573001110001");
        var (ownerResolved, _, byOwner) = await DuplicateAsync(rig, "+573001110002");
        var (_, _, unrelated) = await DuplicateAsync(rig, "+573001110003");
        var (_, offlineResolved, resolvedByEntity) = await DuplicateAsync(rig, "+573001110004");
        await OkAsync(await ResolveAsync(admin, byOwner, Resolution("KEEP_SERVER")));
        await OkAsync(await ResolveAsync(admin, resolvedByEntity, Resolution("KEEP_SERVER")));
        var etagBefore = (await admin.GetAsync($"/api/v1/sync/conflicts/{byEntity}")).Headers.ETag!.Tag;

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{offlineOpen}/anonymize", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{ownerResolved}/anonymize", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{offlineResolved}/anonymize", null)).StatusCode);
        await ProcessOutboxAsync();

        var open = await admin.GetAsync($"/api/v1/sync/conflicts/{byEntity}");
        AssertRedacted(await ReadAsync(open), offlineOpen);
        Assert.NotEqual(etagBefore, open.Headers.ETag!.Tag);
        Assert.Equal("OPEN", (await ReadAsync(open))["status"]!.GetValue<string>());
        AssertRedacted(await ConflictAsync(admin, byOwner), (await ConflictAsync(admin, byOwner))["client_version"]!["id"]!.GetValue<Guid>());
        AssertRedacted(await ConflictAsync(admin, resolvedByEntity), offlineResolved);
        Assert.Equal("RESOLVED", (await ConflictAsync(admin, byOwner))["status"]!.GetValue<string>());
        AssertIntact(await ConflictAsync(admin, unrelated));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_conflicts WHERE id = @id AND version = 1", ("id", unrelated)));
    }

    [Fact]
    public async Task Keeping_the_client_on_a_redacted_conflict_whose_phone_was_withheld_is_not_allowed_and_saves_nothing()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, _, conflict) = await DuplicateAsync(rig, "+573001110011");
        await ExecuteSqlAsync("UPDATE customers.customers SET phone_e164 = NULL WHERE id = @id", ("id", existing));
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET pii_redacted_at = now(), client_version = jsonb_set(client_version, '{phone}', 'null') WHERE id = @id", ("id", conflict));
        var version = await ScalarAsync<int>("SELECT version FROM sync.sync_conflicts WHERE id = @id", ("id", conflict));
        var audits = await AuditCountAsync("sync.conflict.resolved");
        var events = await OutboxCountAsync("sync.conflict_resolved");

        var response = await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT"));

        Assert.Equal("RESOLUTION_NOT_ALLOWED", await CodeOf(response));
        Assert.Contains("redacted", (await ReadAsync(response))["detail"]!.GetValue<string>());
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
        Assert.Equal(version, await ScalarAsync<int>("SELECT version FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
        Assert.Equal(audits, await AuditCountAsync("sync.conflict.resolved"));
        Assert.Equal(events, await OutboxCountAsync("sync.conflict_resolved"));
    }

    [Fact]
    public async Task Keeping_the_client_on_a_resolved_conflict_that_was_redacted_answers_already_resolved()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, conflict) = await DuplicateAsync(rig, "+573001110013");
        await OkAsync(await ResolveAsync(admin, conflict, Resolution("KEEP_SERVER")));
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET pii_redacted_at = now(), client_version = jsonb_set(client_version, '{phone}', 'null') WHERE id = @id", ("id", conflict));

        var response = await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT"));

        Assert.Equal("CONFLICT_ALREADY_RESOLVED", await CodeOf(response));
    }

    [Fact]
    public async Task Keeping_the_client_on_a_redacted_conflict_that_never_had_a_phone_still_resolves()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, conflict) = await DuplicateAsync(rig, "+573001110012");
        await ExecuteSqlAsync(
            "UPDATE sync.sync_conflicts SET pii_redacted_at = now(), client_version = jsonb_set(jsonb_set(client_version, '{phone}', 'null'), '{had_phone}', 'false'), server_version = jsonb_set(server_version, '{created_without}', '[\"email\"]') WHERE id = @id",
            ("id", conflict));

        var item = await OkAsync(await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT")));

        Assert.Equal("RESOLVED", item["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_merge_moves_the_document_of_the_duplicate_to_the_survivor_and_the_archived_row_keeps_no_contact()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig, "+573001110007");
        var document = await ScalarAsync<string>("SELECT document_number FROM customers.customers WHERE id = @id", ("id", offline));
        Assert.NotNull(document);

        await OkAsync(await ResolveAsync(admin, conflict, Resolution("MERGE", "Es la misma persona")));

        Assert.Equal("ARCHIVED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND (document_type IS NOT NULL OR document_number IS NOT NULL OR phone_e164 IS NOT NULL OR email IS NOT NULL)", ("id", offline)));
        Assert.Equal("duplicada", await ScalarAsync<string>("SELECT search_text FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(document, await ScalarAsync<string>("SELECT document_number FROM customers.customers WHERE id = @id", ("id", existing)));
        Assert.Equal("+573001110007", await ScalarAsync<string>("SELECT phone_e164 FROM customers.customers WHERE id = @id", ("id", existing)));
        Assert.Contains(document, await ScalarAsync<string>("SELECT search_text FROM customers.customers WHERE id = @id", ("id", existing)), StringComparison.Ordinal);

        // The document now belongs to the survivor, so a new customer with it is a duplicate of the survivor, never of the archived row.
        var created = await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Otra persona", document_type = "CC", document_number = document }, Json);
        Assert.Equal(HttpStatusCode.Conflict, created.StatusCode);
        Assert.Equal(existing, (await created.Content.ReadFromJsonAsync<JsonNode>())!["existing_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Keeping_the_client_on_a_redacted_conflict_without_the_marker_is_not_allowed_because_it_is_unknown_whether_it_had_a_phone()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, conflict) = await DuplicateAsync(rig, "+573001110014");
        await ExecuteSqlAsync(
            "UPDATE sync.sync_conflicts SET pii_redacted_at = now(), client_version = jsonb_set(client_version, '{phone}', 'null'), server_version = jsonb_set(server_version, '{created_without}', '[\"email\"]') WHERE id = @id",
            ("id", conflict));

        Assert.Equal("RESOLUTION_NOT_ALLOWED", await CodeOf(await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT"))));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
    }

    [Fact]
    public async Task Keeping_the_client_is_not_allowed_when_the_phone_was_accepted_at_creation_the_conflict_came_from_the_email_and_it_was_then_redacted()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var email = $"dueno-{Guid.NewGuid():N}@example.com";
        var created = await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Dueño del correo", email }, Json);
        var owner = IdOf(await OkAsync(created, HttpStatusCode.Created));
        var offline = Guid.NewGuid();
        var response = await PushAsync(rig, Op(OpIdAt(DateTimeOffset.UtcNow.AddMinutes(-3)), "customer.created_offline", new { customer = new { id = offline, name = "Duplicada", phone = "+573001110015", email } }));
        Assert.Equal("CONFLICT", StatusOf(response, 0));
        var conflict = response["results"]![0]!["conflict_id"]!.GetValue<Guid>();
        Assert.Equal("+573001110015", await ScalarAsync<string>("SELECT phone_e164 FROM customers.customers WHERE id = @id", ("id", offline)));

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{owner}/anonymize", null)).StatusCode);
        await ProcessOutboxAsync();

        var redacted = await ConflictAsync(admin, conflict);
        Assert.True(redacted["client_version"]!["had_phone"]!.GetValue<bool>());
        Assert.Equal("RESOLUTION_NOT_ALLOWED", await CodeOf(await ResolveAsync(admin, conflict, Resolution("KEEP_CLIENT"))));
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
    }

    [Fact]
    public async Task A_merge_leaves_an_alias_of_the_duplicate_id_that_points_at_another_customer_as_it_is()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, offline, conflict) = await DuplicateAsync(rig, "+573001110016");
        var other = IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Otra" }, Json), HttpStatusCode.Created));
        await ExecuteSqlAsync("INSERT INTO sync.sync_id_aliases (entity_type, client_id, server_id, created_at, updated_at, version) VALUES ('customer', @c, @s, now(), now(), 1)", ("c", offline), ("s", other));

        await OkAsync(await ResolveAsync(admin, conflict, Resolution("MERGE", "Es la misma persona")));

        // An offline document match reserved the id for another customer: the merge says nothing about that customer, so pushes with the id keep going there.
        Assert.Equal(other, await ScalarAsync<Guid>("SELECT server_id FROM sync.sync_id_aliases WHERE client_id = @c", ("c", offline)));
        Assert.Equal("ARCHIVED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
    }

    [Fact]
    public async Task Anonymizing_an_archived_customer_is_refused_and_anonymizing_the_survivor_anonymizes_the_archived_duplicate()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig, "+573001110017");
        await OkAsync(await ResolveAsync(admin, conflict, Resolution("MERGE", "Es la misma persona")));

        var refused = await admin.PostAsync($"/api/v1/customers/{offline}/anonymize", null);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("merged", (await ReadAsync(refused))["detail"]!.GetValue<string>());
        Assert.Equal("ARCHIVED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{existing}/anonymize", null)).StatusCode);
        await ProcessOutboxAsync();
        await ProcessOutboxAsync();

        Assert.Equal("ANONYMIZED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal("Cliente anonimizado", await ScalarAsync<string>("SELECT full_name FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'customers.customer.anonymized' AND entity_id = @id", ("id", offline.ToString())));
    }

    /// <summary>Resolves a merge for real, then puts the duplicate back in the state of 0.6.x: archived and still holding its contact, which the survivor lacks.</summary>
    private async Task<(Guid Existing, Guid Offline, Guid Conflict, string Document, string Email)> ArchivedWithContactAsync(Rig rig, HttpClient admin, string phone)
    {
        var (existing, offline, conflict) = await DuplicateAsync(rig, phone);
        var document = (await ScalarAsync<string>("SELECT document_number FROM customers.customers WHERE id = @id", ("id", offline)))!;
        await OkAsync(await ResolveAsync(admin, conflict, Resolution("MERGE", "Es la misma persona")));
        var email = $"duplicado-{Guid.NewGuid():N}@example.com";
        await ExecuteSqlAsync("UPDATE customers.customers SET document_type = NULL, document_number = NULL, phone_e164 = NULL, email = NULL WHERE id = @id", ("id", existing));
        await ExecuteSqlAsync("UPDATE customers.customers SET document_type = 'CC', document_number = @d, email = @e WHERE id = @id", ("d", document), ("e", email), ("id", offline));
        await ExecuteSqlAsync("UPDATE sync.sync_settings SET archived_contact_released_at = NULL");
        return (existing, offline, conflict, document, email);
    }

    private Task RunArchivedContactJobAsync() => WithScopeAsync(sp => sp.GetServices<IScheduledJob>().Single(job => job.Name == "sync.archived-contact-release").ExecuteAsync(CancellationToken.None));

    [Fact]
    public async Task The_one_shot_job_moves_the_contact_of_customers_archived_before_the_merge_did_it_and_marks_its_completion()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, _, document, email) = await ArchivedWithContactAsync(rig, admin, "+573001110008");

        await RunArchivedContactJobAsync();

        Assert.Equal(document, await ScalarAsync<string>("SELECT document_number FROM customers.customers WHERE id = @id", ("id", existing)));
        Assert.Equal(email, await ScalarAsync<string>("SELECT email FROM customers.customers WHERE id = @id", ("id", existing)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND (document_type IS NOT NULL OR document_number IS NOT NULL OR phone_e164 IS NOT NULL OR email IS NOT NULL)", ("id", offline)));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_settings WHERE archived_contact_released_at IS NOT NULL"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'customers.customer.archived_contact_released' AND entity_id = @id", ("id", offline.ToString())));
    }

    [Fact]
    public async Task The_one_shot_job_gives_the_archived_contact_to_the_customer_that_finally_stayed_when_the_target_was_merged_again()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (survivor, offline, _, document, _) = await ArchivedWithContactAsync(rig, admin, "+573001110018");
        var final = IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Destino final" }, Json), HttpStatusCode.Created));

        // The survivor of the first merge is itself merged into another customer afterwards: its alias chain moves on.
        await WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            Assert.True((await sp.GetRequiredService<ICustomerMerge>().MergeAsync(survivor, final)).IsSuccess);
            await transaction.CommitAsync();
        });
        // The second merge is recorded as a resolved MERGE conflict, as the conflict endpoint would leave it (copied from the first one).
        await ExecuteSqlAsync(
            """
            INSERT INTO sync.sync_conflicts
            SELECT (jsonb_populate_record(c, jsonb_build_object('id', gen_random_uuid(), 'entity_id', @s, 'merge_target_id', @t))).*
              FROM sync.sync_conflicts c WHERE c.entity_id = @e
            """,
            ("s", survivor), ("t", final), ("e", offline));

        // A routing alias of the final customer that points somewhere else (an id reserved by an offline document match) is not a merge: it is not followed.
        var decoy = IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Sin relación" }, Json), HttpStatusCode.Created));
        await ExecuteSqlAsync("INSERT INTO sync.sync_id_aliases (entity_type, client_id, server_id, created_at, updated_at, version) VALUES ('customer', @f, @d, now(), now(), 1)", ("f", final), ("d", decoy));

        // The conflict still names the survivor of the first merge as its target: the job has to follow the merges to the customer that stayed.
        Assert.Equal(survivor, await ScalarAsync<Guid>("SELECT merge_target_id FROM sync.sync_conflicts WHERE entity_id = @e", ("e", offline)));

        await RunArchivedContactJobAsync();

        Assert.Equal(document, await ScalarAsync<string>("SELECT document_number FROM customers.customers WHERE id = @id", ("id", final)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND (document_number IS NOT NULL OR email IS NOT NULL)", ("id", offline)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND (document_number IS NOT NULL OR email IS NOT NULL)", ("id", survivor)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND document_number IS NOT NULL", ("id", decoy)));
    }

    private async Task<Guid> NewCustomerAsync(Rig rig, string name) =>
        IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = name }, Json), HttpStatusCode.Created));

    /// <summary>Records a resolved MERGE conflict of <paramref name="from"/> into <paramref name="into"/>, copied from the one of <paramref name="template"/> as the conflict endpoint would leave it.</summary>
    private Task RecordMergeAsync(Guid from, Guid into, Guid template) => ExecuteSqlAsync(
        """
        INSERT INTO sync.sync_conflicts
        SELECT (jsonb_populate_record(c, jsonb_build_object('id', gen_random_uuid(), 'entity_id', @s, 'merge_target_id', @t))).*
          FROM sync.sync_conflicts c WHERE c.entity_id = @e
        """,
        ("s", from), ("t", into), ("e", template));

    [Fact]
    public async Task The_one_shot_job_follows_a_chain_of_more_than_eight_merges_to_the_real_final_survivor()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (survivor, offline, _, document, _) = await ArchivedWithContactAsync(rig, admin, "+573001110031");
        var previous = survivor;
        var chain = new List<Guid>();
        for (var i = 0; i < 10; i++)
        {
            var next = await NewCustomerAsync(rig, $"Eslabon {i}");
            await RecordMergeAsync(previous, next, offline);
            chain.Add(next);
            previous = next;
        }

        await RunArchivedContactJobAsync();

        Assert.Equal(document, await ScalarAsync<string>("SELECT document_number FROM customers.customers WHERE id = @id", ("id", chain[^1])));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = ANY(@ids) AND document_number IS NOT NULL", ("ids", chain.Take(9).Append(offline).ToArray())));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_settings WHERE archived_contact_released_at IS NOT NULL"));
    }

    [Fact]
    public async Task The_one_shot_job_leaves_the_archive_untouched_and_unmarked_when_the_recorded_merges_form_a_cycle()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (survivor, offline, _, document, email) = await ArchivedWithContactAsync(rig, admin, "+573001110032");
        var other = await NewCustomerAsync(rig, "Otro");
        await RecordMergeAsync(survivor, other, offline);
        await RecordMergeAsync(other, survivor, offline);

        await RunArchivedContactJobAsync();

        Assert.Equal(document, await ScalarAsync<string>("SELECT document_number FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(email, await ScalarAsync<string>("SELECT email FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = ANY(@ids) AND document_number IS NOT NULL", ("ids", new[] { survivor, other })));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_settings WHERE archived_contact_released_at IS NOT NULL"));
    }

    [Fact]
    public async Task Anonymizing_a_survivor_reaches_an_archived_customer_more_than_eight_merges_away_through_an_anonymized_intermediate()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig, "+573001110033");
        await OkAsync(await ResolveAsync(admin, conflict, Resolution("MERGE", "Es la misma persona")));
        var chain = new List<Guid> { existing };
        for (var i = 0; i < 10; i++)
        {
            var next = await NewCustomerAsync(rig, $"Eslabon {i}");
            await RecordMergeAsync(chain[^1], next, offline);
            chain.Add(next);
        }

        // Everything but the final survivor is archived (the survivor of the real merge was merged again, as the recorded conflicts say), and one intermediate was anonymized earlier (by hand, as an old instance could have left it).
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ARCHIVED' WHERE id = ANY(@ids)", ("ids", chain.Take(10).ToArray()));
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ANONYMIZED', anonymized_at = now() WHERE id = @id", ("id", chain[5]));

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{chain[^1]}/anonymize", null)).StatusCode);
        for (var i = 0; i < 4; i++)
        {
            await ProcessOutboxAsync();
        }

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = ANY(@ids) AND status <> 'ANONYMIZED'", ("ids", chain.Append(offline).ToArray())));
    }

    [Fact]
    public async Task The_one_shot_job_redacts_the_open_conflicts_of_customers_anonymized_under_0_6_x_and_leaves_the_others_intact()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (owner, offlineByOwner, byOwner) = await DuplicateAsync(rig, "+573001110041");
        var (_, offlineByEntity, byEntity) = await DuplicateAsync(rig, "+573001110042");
        var (_, _, unrelated) = await DuplicateAsync(rig, "+573001110043");

        // Anonymized as 0.6.x did: the customer changes, no event is consumed, so no conflict was redacted. The job must not need the event.
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ANONYMIZED', anonymized_at = now() WHERE id = ANY(@ids)", ("ids", new[] { owner, offlineByEntity }));
        AssertIntact(await ConflictAsync(admin, byOwner));
        AssertIntact(await ConflictAsync(admin, byEntity));
        await ExecuteSqlAsync("UPDATE sync.sync_settings SET archived_contact_released_at = NULL");

        await RunArchivedContactJobAsync();

        AssertRedacted(await ConflictAsync(admin, byOwner), offlineByOwner);
        AssertRedacted(await ConflictAsync(admin, byEntity), offlineByEntity);
        AssertIntact(await ConflictAsync(admin, unrelated));
        Assert.Equal("OPEN", (await ConflictAsync(admin, byOwner))["status"]!.GetValue<string>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_settings WHERE archived_contact_released_at IS NOT NULL"));
    }

    [Fact]
    public async Task The_one_shot_job_redacts_an_open_conflict_of_a_customer_merged_into_an_intermediate_anonymized_under_0_6_x()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (upstream, offline, open) = await DuplicateAsync(rig, "+573001110044");
        var intermediate = IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Intermedio" }, Json), HttpStatusCode.Created));
        var final = IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Destino final" }, Json), HttpStatusCode.Created));

        // The chain upstream -> intermediate -> final, recorded by resolved MERGE conflicts that were already redacted (copied from the open one), so no row the
        // job starts from names the intermediate. 0.6.x then anonymized the archived intermediate and its Worker consumed the event without redacting.
        foreach (var (from, to) in new[] { (upstream, intermediate), (intermediate, final) })
        {
            await ExecuteSqlAsync(
                """
                INSERT INTO sync.sync_conflicts
                SELECT (jsonb_populate_record(c, jsonb_build_object('id', gen_random_uuid(), 'entity_id', @f, 'merge_target_id', @t, 'status', 'RESOLVED',
                        'resolution', 'MERGE', 'resolved_at', now(), 'pii_redacted_at', now()))).*
                  FROM sync.sync_conflicts c WHERE c.id = @c
                """,
                ("f", from), ("t", to), ("c", open));
        }

        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ARCHIVED', document_type = NULL, document_number = NULL, phone_e164 = NULL, email = NULL WHERE id = @id", ("id", upstream));
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ANONYMIZED', anonymized_at = now() WHERE id = @id", ("id", intermediate));
        await ExecuteSqlAsync("UPDATE sync.sync_settings SET archived_contact_released_at = NULL");
        AssertIntact(await ConflictAsync(admin, open));

        await RunArchivedContactJobAsync();

        AssertRedacted(await ConflictAsync(admin, open), offline);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_settings WHERE archived_contact_released_at IS NOT NULL"));
    }

    [Fact]
    public async Task The_one_shot_job_anonymizes_a_legacy_archived_duplicate_past_an_intermediate_anonymized_under_0_6_x_instead_of_giving_its_contact_on()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (intermediate, offline, _, document, email) = await ArchivedWithContactAsync(rig, admin, "+573001110045");
        var final = IdOf(await OkAsync(await rig.Cashier.Client.PostAsJsonAsync("/api/v1/customers", new { full_name = "Destino final" }, Json), HttpStatusCode.Created));

        // The intermediate was merged into an active customer, then anonymized as an archived customer by 0.6.x.
        await ExecuteSqlAsync(
            """
            INSERT INTO sync.sync_conflicts
            SELECT (jsonb_populate_record(c, jsonb_build_object('id', gen_random_uuid(), 'entity_id', @s, 'merge_target_id', @t))).*
              FROM sync.sync_conflicts c WHERE c.entity_id = @e
            """,
            ("s", intermediate), ("t", final), ("e", offline));
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ANONYMIZED', anonymized_at = now() WHERE id = @id", ("id", intermediate));

        await RunArchivedContactJobAsync();
        await ProcessOutboxAsync();

        Assert.Equal("ANONYMIZED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND (document_number IS NOT NULL OR email IS NOT NULL OR phone_e164 IS NOT NULL)", ("id", offline)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND (document_number = @d OR email = @e)", ("id", final), ("d", document), ("e", email)));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_settings WHERE archived_contact_released_at IS NOT NULL"));
    }

    [Fact]
    public async Task The_one_shot_job_anonymizes_a_legacy_archived_duplicate_whose_survivor_was_already_anonymized()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (survivor, offline, _, _, _) = await ArchivedWithContactAsync(rig, admin, "+573001110034");
        await ExecuteSqlAsync("UPDATE customers.customers SET status = 'ANONYMIZED', anonymized_at = now() WHERE id = @id", ("id", survivor));

        await RunArchivedContactJobAsync();
        await ProcessOutboxAsync();

        Assert.Equal("ANONYMIZED", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal("Cliente anonimizado", await ScalarAsync<string>("SELECT full_name FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM customers.customers WHERE id = @id AND (document_number IS NOT NULL OR email IS NOT NULL OR phone_e164 IS NOT NULL)", ("id", offline)));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM sync.sync_settings WHERE archived_contact_released_at IS NOT NULL"));
    }

    [Fact]
    public async Task Anonymizing_the_customer_that_stayed_after_a_merge_redacts_the_conflict_of_the_merged_duplicate()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig, "+573001110005");
        var (_, _, unrelated) = await DuplicateAsync(rig, "+573001110006");
        await OkAsync(await ResolveAsync(admin, conflict, Resolution("MERGE", "Es la misma persona")));
        await ExecuteSqlAsync(
            "UPDATE sync.sync_conflicts SET server_version = jsonb_set(jsonb_set(server_version, '{phone_customer_id}', 'null'), '{email_customer_id}', 'null') WHERE id = @id",
            ("id", conflict));

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/customers/{existing}/anonymize", null)).StatusCode);
        await ProcessOutboxAsync();

        AssertRedacted(await ConflictAsync(admin, conflict), offline);
        AssertIntact(await ConflictAsync(admin, unrelated));
    }

    [Fact]
    public async Task Redacting_again_changes_nothing_and_a_redelivered_event_is_idempotent()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, offline, conflict) = await DuplicateAsync(rig);

        async Task DeliverAsync() => await WithScopeAsync(async sp =>
        {
            var consumer = sp.GetServices<IIntegrationEventHandler<OpenPos.Modules.Customers.Contracts.Events.CustomerAnonymized>>().Single();
            await consumer.HandleAsync(
                new IntegrationEventEnvelope<OpenPos.Modules.Customers.Contracts.Events.CustomerAnonymized>(Guid.NewGuid(), "customer.anonymized", DateTimeOffset.UtcNow, null, null, new(offline), 1),
                CancellationToken.None);
        });

        await DeliverAsync();
        var first = await ConflictAsync(admin, conflict);
        var version = first["version"]!.GetValue<int>();
        var redactedAt = await ScalarAsync<DateTime>("SELECT pii_redacted_at FROM sync.sync_conflicts WHERE id = @id", ("id", conflict));
        await DeliverAsync();

        AssertRedacted(first, offline);
        Assert.Equal(version, (await ConflictAsync(admin, conflict))["version"]!.GetValue<int>());
        Assert.Equal(redactedAt, await ScalarAsync<DateTime>("SELECT pii_redacted_at FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));
    }

    [Fact]
    public async Task The_retention_job_redacts_only_resolved_conflicts_older_than_the_setting()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, old) = await DuplicateAsync(rig, "+573002220001");
        var (_, _, recent) = await DuplicateAsync(rig, "+573002220002");
        var (_, _, open) = await DuplicateAsync(rig, "+573002220003");
        var missing = await MissingCustomerConflictAsync(rig);
        await OkAsync(await ResolveAsync(admin, old, Resolution("KEEP_SERVER")));
        await OkAsync(await ResolveAsync(admin, recent, Resolution("KEEP_SERVER")));
        await OkAsync(await ResolveAsync(admin, missing, Resolution("DISCARD")));
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET resolved_at = now() - interval '91 days' WHERE id = ANY(@ids)", ("ids", new[] { old, missing }));
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET resolved_at = now() - interval '89 days' WHERE id = @id", ("id", recent));
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET created_at = now() - interval '200 days' WHERE id = @id", ("id", open));
        var oldVersion = (await ConflictAsync(admin, old))["version"]!.GetValue<int>();

        await RunRetentionJobAsync();

        var redacted = await ConflictAsync(admin, old);
        Assert.NotNull(redacted["pii_redacted_at"]);
        Assert.Null(redacted["client_version"]!["phone"]);
        Assert.Equal(oldVersion + 1, redacted["version"]!.GetValue<int>());
        Assert.Equal("RESOLVED", redacted["status"]!.GetValue<string>());
        AssertIntact(await ConflictAsync(admin, recent));
        AssertIntact(await ConflictAsync(admin, open));
        Assert.Null((await ConflictAsync(admin, missing))["pii_redacted_at"]);
        Assert.Equal("CUSTOMER_MISSING", (await ConflictAsync(admin, missing))["kind"]!.GetValue<string>());

        await RunRetentionJobAsync();
        Assert.Equal(oldVersion + 1, (await ConflictAsync(admin, old))["version"]!.GetValue<int>());
    }

    [Fact]
    public async Task The_retention_job_follows_the_configured_days()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (_, _, conflict) = await DuplicateAsync(rig);
        await OkAsync(await ResolveAsync(admin, conflict, Resolution("KEEP_SERVER")));
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET resolved_at = now() - interval '10 days' WHERE id = @id", ("id", conflict));

        await RunRetentionJobAsync();
        AssertIntact(await ConflictAsync(admin, conflict));

        var tag = (await admin.GetAsync("/api/v1/settings/sync")).Headers.ETag!.Tag;
        var patch = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/settings/sync") { Content = JsonContent.Create(new { conflict_pii_retention_days = 7 }, options: Json) };
        patch.Headers.TryAddWithoutValidation("If-Match", tag);
        await OkAsync(await admin.SendAsync(patch));
        await RunRetentionJobAsync();

        Assert.NotNull((await ConflictAsync(admin, conflict))["pii_redacted_at"]);
    }

    [Fact]
    public async Task A_redacted_conflict_can_still_be_resolved_with_keep_server_and_a_merge_needs_a_target()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var (existing, offline, conflict) = await DuplicateAsync(rig);
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET client_version = client_version || '{\"phone\": null, \"email\": null, \"name\": null}'::jsonb, pii_redacted_at = now(), version = version + 1 WHERE id = @id", ("id", conflict));

        var merge = await ResolveAsync(admin, conflict, Resolution("MERGE", "x"));
        Assert.Equal(HttpStatusCode.BadRequest, merge.StatusCode);
        var body = await ReadAsync(merge);
        Assert.Equal("VALIDATION_FAILED", body["code"]!.GetValue<string>());
        Assert.Contains("merge_target_id", body.ToJsonString());
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM sync.sync_conflicts WHERE id = @id", ("id", conflict)));

        var item = await OkAsync(await ResolveAsync(admin, conflict, Resolution("KEEP_SERVER", "queda el existente")));

        Assert.Equal("KEEP_SERVER", item["resolution"]!.GetValue<string>());
        Assert.NotNull(item["pii_redacted_at"]);
        Assert.Equal("ACTIVE", await ScalarAsync<string>("SELECT status FROM customers.customers WHERE id = @id", ("id", offline)));
        Assert.NotEqual(existing, offline);
    }

    // ----- overdue (RN-6) -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_open_conflict_older_than_48_hours_is_overdue_in_the_list_and_counted_by_the_dashboard()
    {
        var rig = await NewRigAsync();
        var admin = await CreateAdminClientAsync();
        var old = await MissingCustomerConflictAsync(rig);
        var recent = await MissingCustomerConflictAsync(rig);
        var resolvedOld = await MissingCustomerConflictAsync(rig);
        await ExecuteSqlAsync("UPDATE sync.sync_conflicts SET created_at = now() - interval '49 hours' WHERE id = ANY(@ids)", ("ids", new[] { old, resolvedOld }));
        await OkAsync(await ResolveAsync(admin, resolvedOld, Resolution("DISCARD")));

        var list = await OkAsync(await GetAsync(admin, "/api/v1/sync/conflicts"));
        var dashboard = await OkAsync(await GetAsync(admin, "/api/v1/dashboard"));

        bool OverdueOf(Guid id) => list["data"]!.AsArray().Single(node => node!["id"]!.GetValue<Guid>() == id)!["overdue"]!.GetValue<bool>();
        Assert.True(OverdueOf(old));
        Assert.False(OverdueOf(recent));
        Assert.False(OverdueOf(resolvedOld));
        Assert.Equal(1, dashboard["sync_conflicts_overdue"]!.GetValue<int>());
    }

    [Fact]
    public void The_resolved_event_is_in_the_webhook_catalog()
    {
        var catalog = Services.GetRequiredService<OpenPos.Application.Abstractions.Events.IIntegrationEventCatalog>();

        Assert.Contains(catalog.Types, descriptor => descriptor.Type == "sync.conflict_resolved");
    }
}
