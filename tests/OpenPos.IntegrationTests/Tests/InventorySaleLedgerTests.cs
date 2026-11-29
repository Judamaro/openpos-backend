// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>
/// INV-02: the stock side of a sale, driven through <see cref="IInventoryLedger"/> directly because Sales does not exist yet
/// (it will call the same contract inside its complete/void transaction).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InventorySaleLedgerTests(OpenPosFixture fixture) : InventoryTestBase(fixture)
{
    [Fact]
    public async Task A_sale_with_enough_stock_writes_a_SALE_movement_with_its_source_and_returns_the_cost_snapshot()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Cerveza");
        await ReceiveAsync(admin, branch, item.Id, "10", "100");
        await ReceiveAsync(admin, branch, item.Id, "10", "200"); // average 150
        var saleId = Guid.NewGuid();

        var result = await SellAsync(branch, saleId, offline: false, (item.Id, 2m));

        Assert.True(result.IsSuccess);
        var line = result.Value.Single();
        Assert.Equal(item.Id, line.VariantId);
        Assert.Equal(2m, line.Quantity);
        Assert.Equal(150m, line.UnitCost);
        Assert.True(line.StockTracked);
        Assert.Equal(18m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(-2m, (await ScalarAsync<decimal>("SELECT quantity FROM inventory.stock_movements WHERE type = 'SALE' AND variant_id = @v", ("v", item.Id))));
        Assert.Equal(saleId, (await ScalarAsync<Guid>("SELECT source_id FROM inventory.stock_movements WHERE type = 'SALE' AND variant_id = @v", ("v", item.Id))));
        Assert.Equal("SALE", (await ScalarAsync<string>("SELECT source_type FROM inventory.stock_movements WHERE type = 'SALE' AND variant_id = @v", ("v", item.Id))));
        Assert.Equal(150m, (await ScalarAsync<decimal>("SELECT unit_cost FROM inventory.stock_movements WHERE type = 'SALE' AND variant_id = @v", ("v", item.Id))));
        Assert.Equal(18m, (await ScalarAsync<decimal>("SELECT balance_after FROM inventory.stock_movements WHERE type = 'SALE' AND variant_id = @v", ("v", item.Id))));
        Assert.Equal(3, (await OutboxCountAsync("stock.movement_recorded"))); // two receipts and the sale
    }

    [Fact]
    public async Task Lines_of_the_same_variant_are_merged_into_one_movement_and_every_line_gets_the_cost()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Mezcla");
        await ReceiveAsync(admin, branch, item.Id, "10", "80");

        var result = await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m), (item.Id, 3m));

        Assert.Equal(2, result.Value.Count);
        Assert.True(result.Value.All(line => line.UnitCost == 80m));
        Assert.Equal(1, (await MovementCountAsync(item.Id, "SALE")));
        Assert.Equal(5m, (await OnHandAsync(branch, item.Id)));
    }

    [Fact]
    public async Task An_online_sale_without_enough_stock_is_rejected_whole_listing_the_variants_and_writes_nothing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Sin stock A", "SAL-A");
        var b = await CreateVariantAsync(admin, "Sin stock B", "SAL-B");
        var enough = await CreateVariantAsync(admin, "Con stock", "SAL-C");
        await ReceiveAsync(admin, branch, a.Id, "1");
        await ReceiveAsync(admin, branch, enough.Id, "10");
        var movementEvents = await OutboxCountAsync("stock.movement_recorded");

        var result = await SellAsync(branch, Guid.NewGuid(), false, (a.Id, 3m), (b.Id, 1m), (enough.Id, 2m));

        Assert.True(result.IsFailure);
        Assert.Equal("INSUFFICIENT_STOCK", result.Error.Code);
        var items = ((IEnumerable<InsufficientStockItem>)result.Error.Extensions!["variants"]!).ToList();
        Assert.Equal(new[] { "SAL-A", "SAL-B" }, items.Select(item => item.Sku).Order());
        Assert.Equal(1m, items.Single(item => item.Sku == "SAL-A").Available);
        Assert.Equal(3m, items.Single(item => item.Sku == "SAL-A").Requested);
        Assert.Equal(0m, items.Single(item => item.Sku == "SAL-B").Available);
        Assert.Equal(10m, (await OnHandAsync(branch, enough.Id)));
        Assert.Equal(1m, (await OnHandAsync(branch, a.Id)));
        Assert.Equal(0, (await MovementCountAsync(a.Id, "SALE")));
        Assert.Equal(0, (await MovementCountAsync(enough.Id, "SALE")));
        Assert.Equal(movementEvents, (await OutboxCountAsync("stock.movement_recorded")));
    }

    [Fact]
    public async Task An_online_sale_of_a_variant_that_allows_negative_stock_goes_negative_without_a_discrepancy()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Permisivo", allowNegative: true);

        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m))).IsSuccess);

        Assert.Equal(-2m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_discrepancies")));
        Assert.Equal(0, (await OutboxCountAsync("stock.negative_detected")));
    }

    [Fact]
    public async Task An_offline_sale_is_always_accepted_and_leaves_an_open_discrepancy_and_an_event()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Offline", "OFF-1");
        var saleId = Guid.NewGuid();

        var result = await SellAsync(branch, saleId, offline: true, (item.Id, 1m));

        Assert.True(result.IsSuccess);
        Assert.Equal(-1m, (await OnHandAsync(branch, item.Id)));
        Assert.True((await ScalarAsync<bool>("SELECT offline_origin FROM inventory.stock_movements WHERE variant_id = @v", ("v", item.Id))));
        Assert.Equal("OPEN", (await ScalarAsync<string>("SELECT status FROM inventory.stock_discrepancies WHERE sale_id = @s", ("s", saleId))));
        Assert.Equal(1m, (await ScalarAsync<decimal>("SELECT quantity_short FROM inventory.stock_discrepancies WHERE sale_id = @s", ("s", saleId))));
        Assert.Equal(1, (await OutboxCountAsync("stock.negative_detected")));

        var list = await ReadAsync(await admin.GetAsync($"/api/v1/stock-discrepancies?status=OPEN&branch_id={branch}"));
        var row = list["data"]!.AsArray().Single()!;
        Assert.Equal(saleId, row["sale_id"]!.GetValue<Guid>());
        Assert.Equal("OFF-1", row["sku"]!.GetValue<string>());
        Assert.Equal("1.000", row["quantity_short"]!.GetValue<string>());
        Assert.Equal("OPEN", row["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_offline_sale_that_stock_covers_or_a_variant_that_allows_negative_creates_no_discrepancy()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var covered = await CreateVariantAsync(admin, "Cubierto");
        var permissive = await CreateVariantAsync(admin, "Permitido", allowNegative: true);
        await ReceiveAsync(admin, branch, covered.Id, "5");

        Assert.True((await SellAsync(branch, Guid.NewGuid(), true, (covered.Id, 3m), (permissive.Id, 2m))).IsSuccess);

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_discrepancies")));
        Assert.Equal(-2m, (await OnHandAsync(branch, permissive.Id)));
    }

    [Fact]
    public async Task A_partial_shortfall_records_only_the_missing_quantity()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Parcial");
        await ReceiveAsync(admin, branch, item.Id, "3");

        Assert.True((await SellAsync(branch, Guid.NewGuid(), true, (item.Id, 5m))).IsSuccess);

        Assert.Equal(-2m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(2m, (await ScalarAsync<decimal>("SELECT quantity_short FROM inventory.stock_discrepancies")));
    }

    [Fact]
    public async Task A_discrepancy_is_resolved_once_with_inventory_adjust()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Conciliar");
        await SellAsync(branch, Guid.NewGuid(), true, (item.Id, 1m));
        var id = (await ReadAsync(await admin.GetAsync($"/api/v1/stock-discrepancies?status=OPEN&branch_id={branch}")))["data"]![0]!["id"]!.GetValue<Guid>();
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.PostAsJsonAsync($"/api/v1/stock-discrepancies/{id}/resolve", new { note = "x" })).StatusCode);

        var resolved = await admin.PostAsJsonAsync($"/api/v1/stock-discrepancies/{id}/resolve", new { note = "Se recibió la mercancía sin registrar" });

        Assert.True(HttpStatusCode.OK == resolved.StatusCode, await resolved.Content.ReadAsStringAsync());
        var body = await ReadAsync(resolved);
        Assert.Equal("RESOLVED", body["status"]!.GetValue<string>());
        Assert.Equal("Se recibió la mercancía sin registrar", body["resolution_note"]!.GetValue<string>());
        Assert.NotNull(body["resolved_by"]);
        Assert.Empty((await ReadAsync(await admin.GetAsync($"/api/v1/stock-discrepancies?status=OPEN&branch_id={branch}")))["data"]!.AsArray());
        Assert.Single((await ReadAsync(await admin.GetAsync($"/api/v1/stock-discrepancies?status=RESOLVED&branch_id={branch}")))["data"]!.AsArray());

        var again = await admin.PostAsJsonAsync($"/api/v1/stock-discrepancies/{id}/resolve", new { });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/api/v1/stock-discrepancies/{Guid.NewGuid()}/resolve", new { })).StatusCode);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'inventory.discrepancy.resolved'")));
    }

    [Fact]
    public async Task A_variant_that_does_not_track_stock_is_skipped_and_reports_its_standard_cost()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var service = await CreateVariantAsync(admin, "Servicio", trackStock: false, cost: "250.0000");
        var item = await CreateVariantAsync(admin, "Producto");
        await ReceiveAsync(admin, branch, item.Id, "5", "40");

        var result = await SellAsync(branch, Guid.NewGuid(), false, (service.Id, 1m), (item.Id, 1m));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value[0].StockTracked);
        Assert.Equal(250m, result.Value[0].UnitCost);
        Assert.True(result.Value[1].StockTracked);
        Assert.Equal(40m, result.Value[1].UnitCost);
        Assert.Equal(0, (await MovementCountAsync(service.Id)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_levels WHERE variant_id = @v", ("v", service.Id))));
    }

    [Fact]
    public async Task A_sale_of_only_untracked_variants_writes_nothing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var service = await CreateVariantAsync(admin, "Domicilio", trackStock: false);

        var result = await SellAsync(branch, Guid.NewGuid(), false, (service.Id, 2m));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM inventory.stock_movements")));
    }

    [Fact]
    public async Task Invalid_requests_are_rejected_before_touching_stock()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Validar");
        await ReceiveAsync(admin, branch, item.Id, "5");

        Assert.True((await SellAsync(branch, Guid.NewGuid(), false)).IsFailure);
        Assert.Equal("VALIDATION_FAILED", (await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 0m))).Error.Code);
        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (item.Id, -1m))).IsFailure);
        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1.0001m))).IsFailure);
        Assert.Equal("NOT_FOUND", (await SellAsync(branch, Guid.NewGuid(), false, (Guid.NewGuid(), 1m))).Error.Code);
        Assert.Equal(5m, (await OnHandAsync(branch, item.Id)));
    }

    [Fact]
    public async Task Recording_the_same_sale_twice_does_not_sell_the_stock_twice()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Reintento");
        await ReceiveAsync(admin, branch, item.Id, "10", "60");
        var saleId = Guid.NewGuid();

        var first = await SellAsync(branch, saleId, false, (item.Id, 4m));
        var second = await SellAsync(branch, saleId, false, (item.Id, 4m));

        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value[0].UnitCost, second.Value[0].UnitCost);
        Assert.Equal(6m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(1, (await MovementCountAsync(item.Id, "SALE")));
    }

    // ---- void ----

    [Fact]
    public async Task Reversing_a_sale_restores_the_exact_balance_with_movements_that_mirror_the_sale()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Anular A");
        var b = await CreateVariantAsync(admin, "Anular B");
        await ReceiveAsync(admin, branch, a.Id, "10", "100");
        await ReceiveAsync(admin, branch, b.Id, "4", "30");
        var saleId = Guid.NewGuid();
        await SellAsync(branch, saleId, false, (a.Id, 3m), (b.Id, 4m));
        Assert.Equal(7m, (await OnHandAsync(branch, a.Id)));

        // The average moves after the sale: the void must still use the sale's cost.
        await ReceiveAsync(admin, branch, a.Id, "10", "500");

        var result = await WithLedgerAsync(line => line.ReverseSaleAsync(saleId));

        Assert.True(result.IsSuccess);
        Assert.Equal(20m, (await OnHandAsync(branch, a.Id)));
        Assert.Equal(4m, (await OnHandAsync(branch, b.Id)));
        Assert.Equal(3m, (await ScalarAsync<decimal>("SELECT quantity FROM inventory.stock_movements WHERE type = 'SALE_VOID' AND variant_id = @v", ("v", a.Id))));
        Assert.Equal(100m, (await ScalarAsync<decimal>("SELECT unit_cost FROM inventory.stock_movements WHERE type = 'SALE_VOID' AND variant_id = @v", ("v", a.Id))));
        Assert.Equal(30m, (await ScalarAsync<decimal>("SELECT unit_cost FROM inventory.stock_movements WHERE type = 'SALE_VOID' AND variant_id = @v", ("v", b.Id))));
        Assert.Equal(saleId, (await ScalarAsync<Guid>("SELECT source_id FROM inventory.stock_movements WHERE type = 'SALE_VOID' AND variant_id = @v", ("v", b.Id))));
    }

    [Fact]
    public async Task Reversing_a_sale_from_a_plain_balance_returns_to_the_same_on_hand_and_average_cost()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Exacto");
        await ReceiveAsync(admin, branch, item.Id, "10", "123.4567");
        var saleId = Guid.NewGuid();
        await SellAsync(branch, saleId, false, (item.Id, 10m)); // sells everything: on_hand 0

        Assert.True((await WithLedgerAsync(line => line.ReverseSaleAsync(saleId))).IsSuccess);

        Assert.Equal(10m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(123.4567m, (await AvgCostAsync(branch, item.Id)));
    }

    [Fact]
    public async Task Reversing_twice_or_reversing_a_sale_without_stock_movements_is_idempotent()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Idempotente");
        await ReceiveAsync(admin, branch, item.Id, "10");
        var saleId = Guid.NewGuid();
        await SellAsync(branch, saleId, false, (item.Id, 4m));

        Assert.True((await WithLedgerAsync(line => line.ReverseSaleAsync(saleId))).IsSuccess);
        Assert.True((await WithLedgerAsync(line => line.ReverseSaleAsync(saleId))).IsSuccess);
        Assert.True((await WithLedgerAsync(line => line.ReverseSaleAsync(Guid.NewGuid()))).IsSuccess);

        Assert.Equal(10m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(1, (await MovementCountAsync(item.Id, "SALE_VOID")));
    }

    [Fact]
    public async Task Concurrent_reversals_of_the_same_sale_restore_the_stock_once()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Doble anulación");
        await ReceiveAsync(admin, branch, item.Id, "10");
        var saleId = Guid.NewGuid();
        await SellAsync(branch, saleId, false, (item.Id, 4m));

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => WithLedgerAsync(line => line.ReverseSaleAsync(saleId))));

        Assert.True(results.All(outcome => outcome.IsSuccess));
        Assert.Equal(10m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(1, (await MovementCountAsync(item.Id, "SALE_VOID")));
    }

    [Fact]
    public async Task Voiding_an_offline_sale_resolves_its_open_discrepancy()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Offline anulada");
        var saleId = Guid.NewGuid();
        await SellAsync(branch, saleId, true, (item.Id, 2m));

        Assert.True((await WithLedgerAsync(line => line.ReverseSaleAsync(saleId))).IsSuccess);

        Assert.Equal(0m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal("RESOLVED", (await ScalarAsync<string>("SELECT status FROM inventory.stock_discrepancies WHERE sale_id = @s", ("s", saleId))));
    }

    // ---- atomicity ----

    [Fact]
    public async Task An_exception_after_the_movements_are_inserted_and_before_the_commit_leaves_nothing()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Atómico", threshold: "8");
        await ReceiveAsync(admin, branch, item.Id, "10", "70");
        var events = await OutboxCountAsync("stock.movement_recorded");
        var lows = await OutboxCountAsync("stock.low");
        var saleId = Guid.NewGuid();

        await WithScopeAsync(async sp =>
        {
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            var ledger = sp.GetRequiredService<IInventoryLedger>();
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await using var transaction = await unitOfWork.BeginAsync();
                Assert.True((await ledger.RecordSaleAsync(new SaleStockRequest(branch, saleId, false, [new SaleStockLineRequest(item.Id, 5m)]))).IsSuccess);
                throw new InvalidOperationException("injected failure after the movements were inserted, before the commit");
            });
        });

        Assert.Equal(10m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(0, (await MovementCountAsync(item.Id, "SALE")));
        Assert.Equal(events, (await OutboxCountAsync("stock.movement_recorded")));
        Assert.Equal(lows, (await OutboxCountAsync("stock.low")));
        Assert.Equal(0, (await ActiveAlertCountAsync(item.Id)));
    }

    [Fact]
    public async Task A_failure_of_the_caller_after_the_contract_succeeded_rolls_the_stock_back_with_it()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Rollback A");
        var b = await CreateVariantAsync(admin, "Rollback B");
        await ReceiveAsync(admin, branch, a.Id, "10");
        await ReceiveAsync(admin, branch, b.Id, "1");

        await WithScopeAsync(async sp =>
        {
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            var ledger = sp.GetRequiredService<IInventoryLedger>();
            await using var transaction = await unitOfWork.BeginAsync(); // what Sales' transaction decorator does
            Assert.True((await ledger.RecordSaleAsync(new SaleStockRequest(branch, Guid.NewGuid(), false, [new SaleStockLineRequest(a.Id, 2m)]))).IsSuccess);

            // Not committed on the caller's behalf: another connection still sees the old balance.
            Assert.Equal(10m, (await OnHandAsync(branch, a.Id)));

            var failing = await ledger.RecordSaleAsync(new SaleStockRequest(branch, Guid.NewGuid(), false, [new SaleStockLineRequest(b.Id, 5m)]));
            Assert.Equal("INSUFFICIENT_STOCK", failing.Error.Code);
            await transaction.RollbackAsync(CancellationToken.None);
        });

        Assert.Equal(10m, (await OnHandAsync(branch, a.Id)));
        Assert.Equal(0, (await MovementCountAsync(a.Id, "SALE")));
    }

    [Fact]
    public async Task The_contract_commits_its_own_transaction_when_the_caller_has_none()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Autónomo");
        await ReceiveAsync(admin, branch, item.Id, "3");

        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1m))).IsSuccess);

        Assert.Equal(2m, (await OnHandAsync(branch, item.Id)));
        Assert.False((await TransactionIsOpenAsync()));
    }

    // ---- concurrency ----

    [Fact]
    public async Task Fifty_simultaneous_sales_over_ten_units_succeed_exactly_ten_times()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Carrera ventas");
        await ReceiveAsync(admin, branch, item.Id, "10", "100");

        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1m))));

        Assert.Equal(10, results.Count(outcome => outcome.IsSuccess));
        Assert.True((results.Where(outcome => outcome.IsFailure)).All(outcome => outcome.Error.Code == "INSUFFICIENT_STOCK"));
        Assert.Equal(0m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(10, (await MovementCountAsync(item.Id, "SALE")));
        Assert.Equal(0m, (await MovementSumAsync(branch, item.Id)));
    }

    [Fact]
    public async Task Fifty_simultaneous_mixed_adjustments_and_sales_over_ten_units_leave_exactly_zero()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Mixto");
        await ReceiveAsync(admin, branch, item.Id, "10", "100");

        var tasks = Enumerable.Range(0, 50).Select(async index =>
            index % 2 == 0
                ? (await AdjustAsync(admin, branch, "DAMAGE", [Line(item.Id, "-1")])).StatusCode == HttpStatusCode.Created
                : (await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1m))).IsSuccess);
        var outcomes = await Task.WhenAll(tasks);

        Assert.Equal(10, outcomes.Count(succeeded => succeeded));
        Assert.Equal(0m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(0m, (await MovementSumAsync(branch, item.Id)));
    }

    [Fact]
    public async Task Two_tills_selling_the_last_unit_at_the_same_time_exactly_one_wins()
    {
        var (admin, branch) = await AdminAndBranchAsync();

        for (var round = 0; round < 6; round++)
        {
            var item = await CreateVariantAsync(admin, $"Última unidad {round}");
            await ReceiveAsync(admin, branch, item.Id, "1", "50");
            var gate = new TaskCompletionSource();

            var tasks = Enumerable.Range(0, 2).Select(async _ =>
            {
                await gate.Task;
                return await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 1m));
            }).ToList();
            gate.SetResult();
            var results = await Task.WhenAll(tasks);

            Assert.True(1 == (results.Count(outcome => outcome.IsSuccess)), $"round {round}");
            Assert.Equal("INSUFFICIENT_STOCK", results.Single(outcome => outcome.IsFailure).Error.Code);
            Assert.Equal(0m, (await OnHandAsync(branch, item.Id)));
        }
    }

    [Fact]
    public async Task Sales_of_several_variants_in_opposite_order_never_deadlock()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var a = await CreateVariantAsync(admin, "Interbloqueo A");
        var b = await CreateVariantAsync(admin, "Interbloqueo B");
        await ReceiveAsync(admin, branch, a.Id, "100");
        await ReceiveAsync(admin, branch, b.Id, "100");

        var results = await Task.WhenAll(Enumerable.Range(0, 30).Select(index =>
            index % 2 == 0
                ? SellAsync(branch, Guid.NewGuid(), false, (a.Id, 1m), (b.Id, 1m))
                : SellAsync(branch, Guid.NewGuid(), false, (b.Id, 1m), (a.Id, 1m))));

        Assert.True(results.All(outcome => outcome.IsSuccess));
        Assert.Equal(70m, (await OnHandAsync(branch, a.Id)));
        Assert.Equal(70m, (await OnHandAsync(branch, b.Id)));
    }

    [Fact]
    public async Task Stock_in_one_branch_is_independent_of_another()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Sucursales");
        var other = Guid.NewGuid();
        await ReceiveAsync(admin, branch, item.Id, "5");

        Assert.Equal("INSUFFICIENT_STOCK", (await SellAsync(other, Guid.NewGuid(), false, (item.Id, 1m))).Error.Code);
        Assert.True((await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 5m))).IsSuccess);

        Assert.Equal(0m, (await OnHandAsync(branch, item.Id)));
        Assert.Equal(0m, (await OnHandAsync(other, item.Id)));
    }

    // ---- POS integration ----

    [Fact]
    public async Task The_POS_search_shows_the_real_available_stock_and_nothing_for_untracked_items()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Galletas surtidas", "POS-GAL");
        var service = await CreateVariantAsync(admin, "Galletas servicio", "POS-SRV", trackStock: false);
        await ReceiveAsync(admin, branch, item.Id, "9", "10");
        await SellAsync(branch, Guid.NewGuid(), false, (item.Id, 2m));
        var cashier = await CreateCashierClientAsync();

        var data = (await ReadAsync(await cashier.Client.GetAsync("/api/v1/pos/search?q=galletas")))["data"]!.AsArray();

        Assert.Equal(7m, decimal.Parse(data.Single(node => node!["sku"]!.GetValue<string>() == "POS-GAL")!["stock_available"]!.ToString(), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(data.Single(node => node!["sku"]!.GetValue<string>() == "POS-SRV")!["stock_available"]);
        _ = service;
    }

    [Fact]
    public async Task The_real_stock_query_replaces_the_null_implementation_registered_by_Catalog()
    {
        await CompleteSetupAsync();

        await WithScopeAsync(sp =>
        {
            Assert.Equal("StockAvailabilityQuery", sp.GetRequiredService<IStockAvailabilityQuery>().GetType().Name);
            Assert.Single(sp.GetServices<IStockAvailabilityQuery>());
            return Task.CompletedTask;
        });
    }
}
