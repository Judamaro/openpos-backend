// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Tests;

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("José Ángel Peña", "jose angel pena")]
    [InlineData("  MUÑOZ ", "munoz")]
    public void Fold_removes_accents_and_case(string input, string expected) => Assert.Equal(expected, CustomerSearchText.Fold(input));

    [Fact]
    public void The_search_text_holds_name_document_phone_digits_and_email()
    {
        var text = CustomerSearchText.Build("María Gómez", "900123456-8", "+573001234567", "Maria@Tienda.co");

        Assert.Contains("maria gomez", text);
        Assert.Contains("900123456-8", text);
        Assert.Contains("900123456", text);
        Assert.Contains("573001234567", text);
        Assert.Contains("3001234567", text);
        Assert.Contains("maria@tienda.co", text);
    }

    [Theory]
    [InlineData("jose", new[] { "jose" })]
    [InlineData("José  Peña", new[] { "jose", "pena" })]
    [InlineData("300 123 4567", new[] { "3001234567" })]
    [InlineData("+57 (300) 123-4567", new[] { "573001234567" })]
    [InlineData("  ", new string[0])]
    [InlineData("12", new[] { "12" })]
    public void Query_terms_fold_the_words_and_reduce_a_phone_to_digits(string query, string[] expected) =>
        Assert.Equal(expected, CustomerSearchText.QueryTerms(query).ToArray());
}
