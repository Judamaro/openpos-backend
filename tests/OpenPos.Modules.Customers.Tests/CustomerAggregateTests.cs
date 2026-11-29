// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

public sealed class CustomerAggregateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 14, 0, 0, TimeSpan.Zero);

    private static Customer Create(string? name = "Ana Pérez", string? docType = null, string? docNumber = null, string? phone = null, string? email = null, bool optIn = false, string? policy = null) =>
        Customer.Create(null, Now, CustomerType.Person, name, docType, docNumber, phone, email, null, null, null, optIn, policy, null, null).Value;

    [Fact]
    public void Only_the_name_is_required()
    {
        var customer = Create();

        Assert.Equal("Ana Pérez", customer.FullName);
        Assert.Null(customer.DocumentNumber);
        Assert.False(customer.IsSystem);
        Assert.Equal(CustomerStatus.Active, customer.Status);
        Assert.Contains("ana perez", customer.SearchText);
        Assert.Equal("full_name", Customer.Create(null, Now, CustomerType.Person, "  ", null, null, null, null, null, null, null, false, null, null, null).Error.Errors![0].Field);
    }

    [Fact]
    public void Document_type_and_number_go_together() =>
        Assert.True(Customer.Create(null, Now, CustomerType.Person, "Ana", "CC", null, null, null, null, null, null, false, null, null, null).IsFailure);

    [Fact]
    public void The_marketing_opt_in_needs_the_policy_version_and_records_the_consent_moment()
    {
        Assert.Equal("privacy_policy_version", Customer.Create(null, Now, CustomerType.Person, "Ana", null, null, null, null, null, null, null, true, null, null, null).Error.Errors![0].Field);

        var customer = Create(optIn: true, policy: "2026-01");

        Assert.True(customer.MarketingOptIn);
        Assert.Equal("2026-01", customer.PrivacyPolicyVersion);
        Assert.Equal(Now, customer.ConsentAt);
    }

    [Fact]
    public void Updating_reports_the_changed_fields_and_refreshes_the_search_text()
    {
        var customer = Create();

        var changed = customer.Update(new CustomerPatch(FullName: "Ana María Pérez", PhoneE164: Patchable<string?>.Of("+573001234567"), Notes: Patchable<string?>.Of("VIP")), Now);

        Assert.Equal(new[] { "full_name", "phone", "notes" }, changed.Value);
        Assert.Contains("ana maria perez", customer.SearchText);
        Assert.Contains("3001234567", customer.SearchText);
        Assert.Empty(customer.Update(new CustomerPatch(FullName: "Ana María Pérez"), Now).Value);
    }

    [Fact]
    public void A_field_sent_as_null_is_cleared_and_an_unset_one_stays()
    {
        var customer = Create(phone: "+573001234567", email: "a@b.co");

        Assert.True(customer.Update(new CustomerPatch(PhoneE164: Patchable<string?>.Of(null)), Now).IsSuccess);

        Assert.Null(customer.PhoneE164);
        Assert.Equal("a@b.co", customer.Email);
    }

    [Fact]
    public void The_system_customer_cannot_be_changed_or_anonymized()
    {
        var system = Customer.CreateSystemCustomer(Guid.NewGuid(), "Consumidor final");

        Assert.Equal("SYSTEM_CUSTOMER_IMMUTABLE", system.Update(new CustomerPatch(FullName: "Otro"), Now).Error.Code);
        Assert.Equal("SYSTEM_CUSTOMER_IMMUTABLE", system.Anonymize(Now).Error.Code);
        Assert.Equal("Consumidor final", system.FullName);
    }

    [Fact]
    public void Anonymizing_erases_the_personal_data_and_keeps_the_id()
    {
        var customer = Create(docType: "CC", docNumber: "123456789", phone: "+573001234567", email: "ana@example.com", optIn: true, policy: "v1");
        var id = customer.Id;

        Assert.True(customer.Anonymize(Now).IsSuccess);

        Assert.Equal(id, customer.Id);
        Assert.Equal(Customer.AnonymizedName, customer.FullName);
        Assert.Null(customer.DocumentType);
        Assert.Null(customer.DocumentNumber);
        Assert.Null(customer.PhoneE164);
        Assert.Null(customer.Email);
        Assert.False(customer.MarketingOptIn);
        Assert.Null(customer.ConsentAt);
        Assert.Equal(CustomerStatus.Anonymized, customer.Status);
        Assert.Equal(Now, customer.AnonymizedAt);
        Assert.DoesNotContain("ana", customer.SearchText);
        Assert.Equal("INVALID_STATE", customer.Update(new CustomerPatch(FullName: "Back"), Now).Error.Code);
    }
}
