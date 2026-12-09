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
