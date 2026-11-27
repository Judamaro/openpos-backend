// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Customers.Application.Services;
using OpenPos.Modules.Customers.Domain;
using OpenPos.SharedKernel;

namespace OpenPos.Modules.Customers.Tests;

public sealed class NormalizationTests
{
    [Theory]
    [InlineData("300 123 4567", "+573001234567")]
    [InlineData("3001234567", "+573001234567")]
    [InlineData("(300) 123-4567", "+573001234567")]
    [InlineData("+57 300 123 4567", "+573001234567")]
    [InlineData("03001234567", "+573001234567")]
    [InlineData("+1 415 555 2671", "+14155552671")]
    [InlineData("00 34 612 345 678", "+34612345678")]
    public void Phones_are_normalized_to_E164_with_57_by_default(string input, string expected) =>
        CustomerInputNormalizer.Phone(input).Value.ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_phone_clears_the_field(string? input) => CustomerInputNormalizer.Phone(input).Value.ShouldBeNull();

    [Theory]
    [InlineData("abc")]
    [InlineData("12")]
    [InlineData("300-ABC-4567")]
    public void An_implausible_phone_is_rejected(string input) => CustomerInputNormalizer.Phone(input).IsFailure.ShouldBeTrue();

    [Fact]
    public void Emails_are_lower_cased_and_trimmed()
    {
        CustomerInputNormalizer.EmailAddress("  Ana.Perez@Example.COM ").Value.ShouldBe("ana.perez@example.com");
        CustomerInputNormalizer.EmailAddress("").Value.ShouldBeNull();
        CustomerInputNormalizer.EmailAddress("no-at-sign").IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Lock_keys_cover_only_the_values_that_are_present()
    {
        CustomerInputNormalizer.LockKeys(null, null, null, null).ShouldBeEmpty();
        CustomerInputNormalizer.LockKeys("CC", "123456", "+573001234567", "a@b.co").Count.ShouldBe(3);
    }
}

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("José Ángel Peña", "jose angel pena")]
    [InlineData("  MUÑOZ ", "munoz")]
    public void Fold_removes_accents_and_case(string input, string expected) => CustomerSearchText.Fold(input).ShouldBe(expected);

    [Fact]
    public void The_search_text_holds_name_document_phone_digits_and_email()
    {
        var text = CustomerSearchText.Build("María Gómez", "900123456-8", "+573001234567", "Maria@Tienda.co");

        text.ShouldContain("maria gomez");
        text.ShouldContain("900123456-8");
        text.ShouldContain("900123456");
        text.ShouldContain("573001234567");
        text.ShouldContain("3001234567");
        text.ShouldContain("maria@tienda.co");
    }

    [Theory]
    [InlineData("jose", new[] { "jose" })]
    [InlineData("José  Peña", new[] { "jose", "pena" })]
    [InlineData("300 123 4567", new[] { "3001234567" })]
    [InlineData("+57 (300) 123-4567", new[] { "573001234567" })]
    [InlineData("  ", new string[0])]
    [InlineData("12", new[] { "12" })]
    public void Query_terms_fold_the_words_and_reduce_a_phone_to_digits(string query, string[] expected) =>
        CustomerSearchText.QueryTerms(query).ToArray().ShouldBe(expected);
}

public sealed class CustomerAggregateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 14, 0, 0, TimeSpan.Zero);

    private static Customer Create(string? name = "Ana Pérez", string? docType = null, string? docNumber = null, string? phone = null, string? email = null, bool optIn = false, string? policy = null) =>
        Customer.Create(null, Now, CustomerType.Person, name, docType, docNumber, phone, email, null, null, null, optIn, policy, null, null).Value;

    [Fact]
    public void Only_the_name_is_required()
    {
        var customer = Create();

        customer.FullName.ShouldBe("Ana Pérez");
        customer.DocumentNumber.ShouldBeNull();
        customer.IsSystem.ShouldBeFalse();
        customer.Status.ShouldBe(CustomerStatus.Active);
        customer.SearchText.ShouldContain("ana perez");
        Customer.Create(null, Now, CustomerType.Person, "  ", null, null, null, null, null, null, null, false, null, null, null).Error.Errors![0].Field.ShouldBe("full_name");
    }

    [Fact]
    public void Document_type_and_number_go_together() =>
        Customer.Create(null, Now, CustomerType.Person, "Ana", "CC", null, null, null, null, null, null, false, null, null, null).IsFailure.ShouldBeTrue();

    [Fact]
    public void The_marketing_opt_in_needs_the_policy_version_and_records_the_consent_moment()
    {
        Customer.Create(null, Now, CustomerType.Person, "Ana", null, null, null, null, null, null, null, true, null, null, null).Error.Errors![0].Field.ShouldBe("privacy_policy_version");

        var customer = Create(optIn: true, policy: "2026-01");

        customer.MarketingOptIn.ShouldBeTrue();
        customer.PrivacyPolicyVersion.ShouldBe("2026-01");
        customer.ConsentAt.ShouldBe(Now);
    }

    [Fact]
    public void Updating_reports_the_changed_fields_and_refreshes_the_search_text()
    {
        var customer = Create();

        var changed = customer.Update(new CustomerPatch(FullName: "Ana María Pérez", PhoneE164: Patchable<string?>.Of("+573001234567"), Notes: Patchable<string?>.Of("VIP")), Now);

        changed.Value.ShouldBe(["full_name", "phone", "notes"]);
        customer.SearchText.ShouldContain("ana maria perez");
        customer.SearchText.ShouldContain("3001234567");
        customer.Update(new CustomerPatch(FullName: "Ana María Pérez"), Now).Value.ShouldBeEmpty();
    }

    [Fact]
    public void A_field_sent_as_null_is_cleared_and_an_unset_one_stays()
    {
        var customer = Create(phone: "+573001234567", email: "a@b.co");

        customer.Update(new CustomerPatch(PhoneE164: Patchable<string?>.Of(null)), Now).IsSuccess.ShouldBeTrue();

        customer.PhoneE164.ShouldBeNull();
        customer.Email.ShouldBe("a@b.co");
    }

    [Fact]
    public void The_system_customer_cannot_be_changed_or_anonymized()
    {
        var system = Customer.CreateSystemCustomer(Guid.NewGuid(), "Consumidor final");

        system.Update(new CustomerPatch(FullName: "Otro"), Now).Error.Code.ShouldBe("SYSTEM_CUSTOMER_IMMUTABLE");
        system.Anonymize(Now).Error.Code.ShouldBe("SYSTEM_CUSTOMER_IMMUTABLE");
        system.FullName.ShouldBe("Consumidor final");
    }

    [Fact]
    public void Anonymizing_erases_the_personal_data_and_keeps_the_id()
    {
        var customer = Create(docType: "CC", docNumber: "123456789", phone: "+573001234567", email: "ana@example.com", optIn: true, policy: "v1");
        var id = customer.Id;

        customer.Anonymize(Now).IsSuccess.ShouldBeTrue();

        customer.Id.ShouldBe(id);
        customer.FullName.ShouldBe(Customer.AnonymizedName);
        customer.DocumentType.ShouldBeNull();
        customer.DocumentNumber.ShouldBeNull();
        customer.PhoneE164.ShouldBeNull();
        customer.Email.ShouldBeNull();
        customer.MarketingOptIn.ShouldBeFalse();
        customer.ConsentAt.ShouldBeNull();
        customer.Status.ShouldBe(CustomerStatus.Anonymized);
        customer.AnonymizedAt.ShouldBe(Now);
        customer.SearchText.ShouldNotContain("ana");
        customer.Update(new CustomerPatch(FullName: "Back"), Now).Error.Code.ShouldBe("INVALID_STATE");
    }
}
