// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Cash.Contracts;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>PAG-01 (payment methods) and the per-register cash settings (CAJ-01/02/04).</summary>
public sealed class CashPaymentMethodTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    [Fact]
    public async Task The_default_methods_are_cash_card_and_transfer()
    {
        var cashier = await CreateCashierClientAsync();

        var list = (await GetOkAsync(cashier.Client, "/api/v1/payment-methods?active=true"))["data"]!.AsArray();

        list.Select(m => m!["code"]!.GetValue<string>()).ShouldBe(["cash", "card", "transfer"]);
        var cash = list[0]!;
        cash["name"]!.GetValue<string>().ShouldBe("Efectivo");
        cash["kind"]!.GetValue<string>().ShouldBe("CASH");
        cash["opens_drawer"]!.GetValue<bool>().ShouldBeTrue();
        cash["requires_reference"]!.GetValue<bool>().ShouldBeFalse();
        cash["id"]!.GetValue<Guid>().ShouldBe(PaymentMethodIds.Cash);
        var card = list[1]!;
        card["name"]!.GetValue<string>().ShouldBe("Tarjeta datáfono");
        card["kind"]!.GetValue<string>().ShouldBe("CARD");
        card["requires_reference"]!.GetValue<bool>().ShouldBeTrue();
        card["plugin_provider"].ShouldBeNull();
        card["branch_ids"].ShouldBeNull();
        list[2]!["kind"]!.GetValue<string>().ShouldBe("TRANSFER");
        list[2]!["requires_reference"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task Listing_needs_authentication_but_not_a_special_permission()
    {
        await CompleteSetupAsync();

        (await GetAsync(Client, "/api/v1/payment-methods?active=true")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var nobody = CreateAuthenticatedClient("sales.create");
        (await GetAsync(nobody, "/api/v1/payment-methods?active=true")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_administrator_creates_updates_and_deactivates_a_method()
    {
        var admin = await CreateAdminClientAsync();

        var created = await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "Wallet", name = "Billetera digital", kind = "OTHER", requires_reference = true, sort_order = 10, plugin_provider = "acme-pay" });

        created["code"]!.GetValue<string>().ShouldBe("wallet");
        created["status"]!.GetValue<string>().ShouldBe("ACTIVE");
        created["plugin_provider"]!.GetValue<string>().ShouldBe("acme-pay");
        var id = IdOf(created);

        var patched = await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { name = "Billetera", sort_order = 5 }, "\"1\"");
        patched.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await ReadAsync(patched);
        body["name"]!.GetValue<string>().ShouldBe("Billetera");
        body["version"]!.GetValue<int>().ShouldBe(2);

        (await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { status = "INACTIVE" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { status = "INACTIVE" }, "\"2\"")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var cashier = await CreateCashierClientAsync();
        var active = (await GetOkAsync(cashier.Client, "/api/v1/payment-methods?active=true"))["data"]!.AsArray();
        active.Select(m => m!["code"]!.GetValue<string>()).ShouldNotContain("wallet");
        (await GetOkAsync(admin, "/api/v1/payment-methods"))["data"]!.AsArray().Count.ShouldBe(4);
        (await GetOkAsync(admin, "/api/v1/payment-methods?active=false"))["data"]!.AsArray().Count.ShouldBe(1);
        (await AuditCountAsync("cash.payment_method.created")).ShouldBe(1);
        (await AuditCountAsync("cash.payment_method.updated")).ShouldBe(2);
    }

    [Fact]
    public async Task Patching_needs_if_match_and_the_code_must_be_unique_and_well_formed()
    {
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));

        (await SendAsync(admin, HttpMethod.Patch, $"/api/v1/payment-methods/{id}", new { name = "x" })).StatusCode.ShouldBe((HttpStatusCode)428);
        (await FailureAsync(await PostAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Otro", kind = "OTHER" }))).ShouldBe((HttpStatusCode.Conflict, "CODE_TAKEN"));
        (await FailureAsync(await PostAsync(admin, "/api/v1/payment-methods", new { code = "CASH", name = "Otro", kind = "OTHER" }))).Code.ShouldBe("CODE_TAKEN");
        (await PostAsync(admin, "/api/v1/payment-methods", new { code = "no good", name = "Otro", kind = "OTHER" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PostAsync(admin, "/api/v1/payment-methods", new { code = "ok-code", name = "", kind = "OTHER" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_method_can_be_limited_to_some_branches()
    {
        var admin = await CreateAdminClientAsync();
        var setup = await CompleteSetupAsync();
        var other = Guid.CreateVersion7();
        var id = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "local", name = "Local", kind = "OTHER", branch_ids = new[] { other } }));

        (await GetOkAsync(admin, $"/api/v1/payment-methods?active=true&branch_id={setup.BranchId}"))["data"]!.AsArray().Select(m => m!["code"]!.GetValue<string>()).ShouldNotContain("local");
        (await GetOkAsync(admin, $"/api/v1/payment-methods?active=true&branch_id={other}"))["data"]!.AsArray().Select(m => m!["code"]!.GetValue<string>()).ShouldContain("local");

        var cleared = await PatchAsync(admin, $"/api/v1/payment-methods/{id}", new { branch_ids = (Guid[]?)null }, "\"1\"");
        (await ReadAsync(cleared))["branch_ids"].ShouldBeNull();
        (await GetOkAsync(admin, $"/api/v1/payment-methods?active=true&branch_id={setup.BranchId}"))["data"]!.AsArray().Select(m => m!["code"]!.GetValue<string>()).ShouldContain("local");
    }

    [Fact]
    public async Task Only_a_payments_administrator_manages_methods()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var id = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));

        (await PostAsync(cashier.Client, "/api/v1/payment-methods", new { code = "x1", name = "X", kind = "OTHER" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await PatchAsync(cashier.Client, $"/api/v1/payment-methods/{id}", new { name = "x" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.Client.DeleteAsync($"/api/v1/payment-methods/{id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(cashier.Client, $"/api/v1/payment-methods/{id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_method_without_payments_can_be_deleted_but_a_used_one_can_only_be_deactivated()
    {
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var unused = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "gift", name = "Bono", kind = "VOUCHER" }));
        var session = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId));
        await SellByCardAsync(session, 5000m);

        (await admin.DeleteAsync($"/api/v1/payment-methods/{unused}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetAsync(admin, $"/api/v1/payment-methods/{unused}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await FailureAsync(await admin.DeleteAsync($"/api/v1/payment-methods/{PaymentMethodIds.Card}"))).ShouldBe((HttpStatusCode.Conflict, "INVALID_STATE"));
        (await admin.DeleteAsync($"/api/v1/payment-methods/{Guid.CreateVersion7()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_last_active_cash_method_cannot_be_deactivated_changed_or_deleted()
    {
        var admin = await CreateAdminClientAsync();

        (await FailureAsync(await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Cash}", new { status = "INACTIVE" }, "\"1\""))).Code.ShouldBe("INVALID_STATE");
        (await FailureAsync(await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Cash}", new { kind = "OTHER" }, "\"1\""))).Code.ShouldBe("INVALID_STATE");
        (await FailureAsync(await admin.DeleteAsync($"/api/v1/payment-methods/{PaymentMethodIds.Cash}"))).Code.ShouldBe("INVALID_STATE");

        await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "cash-eur", name = "Efectivo EUR", kind = "CASH" });
        (await PatchAsync(admin, $"/api/v1/payment-methods/{PaymentMethodIds.Cash}", new { status = "INACTIVE" }, "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Sales_resolve_methods_by_id_or_by_code_through_the_catalog_contract()
    {
        var admin = await CreateAdminClientAsync();
        await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "retired", name = "Retirado", kind = "OTHER", status = "INACTIVE" });
        var retired = (await GetOkAsync(admin, "/api/v1/payment-methods"))["data"]!.AsArray().Single(m => m!["code"]!.GetValue<string>() == "retired")!;
        await PatchAsync(admin, $"/api/v1/payment-methods/{IdOf(retired)}", new { status = "INACTIVE" }, "\"1\"");
        var setup = await CompleteSetupAsync();

        var catalog = await WithScopeAsync(async sp =>
        {
            var methods = sp.GetRequiredService<IPaymentMethodCatalog>();
            return (
                await methods.GetByIdsAsync([PaymentMethodIds.Cash, Guid.CreateVersion7()]),
                await methods.GetByCodesAsync(["CARD", "transfer", "nope"]),
                await methods.ListActiveAsync(setup.BranchId),
                await methods.GetByCodesAsync(["retired"]));
        });

        catalog.Item1.Single().Kind.ShouldBe(PaymentMethodKind.Cash);
        catalog.Item1.Single().OpensDrawer.ShouldBeTrue();
        catalog.Item2.Select(m => m.Code).ShouldBe(["card", "transfer"], ignoreOrder: true);
        catalog.Item2.Single(m => m.Code == "card").RequiresReference.ShouldBeTrue();
        catalog.Item3.Select(m => m.Code).ShouldBe(["cash", "card", "transfer"]);
        catalog.Item4.Single().IsActive.ShouldBeFalse();
        catalog.Item4.Single().IsAvailableIn(setup.BranchId).ShouldBeFalse();
    }

    // ----- register settings --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Register_cash_settings_default_and_can_be_replaced()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var url = $"/api/v1/registers/{setup.RegisterId}/cash-settings";

        var defaults = await GetOkAsync(admin, url);
        defaults["allow_shared_session"]!.GetValue<bool>().ShouldBeFalse();
        defaults["blind_close"]!.GetValue<bool>().ShouldBeTrue();
        Dec(defaults["opening_difference_threshold"]).ShouldBe(0m);
        Dec(defaults["closing_tolerance"]).ShouldBe(2000m);
        Dec(defaults["withdrawal_approval_threshold"]).ShouldBe(500000m);

        var saved = await OkAsync(await PutAsync(admin, url, new { allow_shared_session = true, blind_close = false, opening_difference_threshold = "1000.0000", closing_tolerance = "5000.0000", withdrawal_approval_threshold = 250000 }, null));
        saved["allow_shared_session"]!.GetValue<bool>().ShouldBeTrue();
        saved["blind_close"]!.GetValue<bool>().ShouldBeFalse();
        Dec(saved["closing_tolerance"]).ShouldBe(5000m);
        Dec(saved["withdrawal_approval_threshold"]).ShouldBe(250000m);

        var disabled = await OkAsync(await PutAsync(admin, url, new { withdrawal_approval_threshold = (decimal?)null }, null));
        disabled["withdrawal_approval_threshold"].ShouldBeNull();
        disabled["allow_shared_session"]!.GetValue<bool>().ShouldBeFalse("a PUT replaces every field: absent ones take their default");
        (await AuditCountAsync("cash.register_settings.updated")).ShouldBe(2);
    }

    [Fact]
    public async Task Register_cash_settings_are_validated_and_need_the_branch_management_permission()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var url = $"/api/v1/registers/{setup.RegisterId}/cash-settings";

        (await PutAsync(admin, url, new { closing_tolerance = "-1.0000" }, null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PutAsync(admin, $"/api/v1/registers/{Guid.CreateVersion7()}/cash-settings", new { }, null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync(admin, $"/api/v1/registers/{Guid.CreateVersion7()}/cash-settings")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PutAsync(cashier.Client, url, new { blind_close = false }, null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(cashier.Client, url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
