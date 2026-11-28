// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>Validates the length of the text of <see cref="SearchCustomersQuery"/>.</summary>
internal sealed class SearchCustomersQueryValidator : AbstractValidator<SearchCustomersQuery>
{
    /// <summary>Initializes the rules.</summary>
    public SearchCustomersQueryValidator() => RuleFor(query => query.Q).MaximumLength(100);
}
