// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>Validates the lengths of the free-text fields of <see cref="CreateCustomerCommand"/>.</summary>
internal sealed class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    /// <summary>Initializes the rules.</summary>
    public CreateCustomerCommandValidator()
    {
        RuleFor(command => command.FullName).NotEmpty().MaximumLength(200);
        RuleFor(command => command.Address).MaximumLength(300);
        RuleFor(command => command.City).MaximumLength(100);
        RuleFor(command => command.TaxRegime).MaximumLength(60);
        RuleFor(command => command.Notes).MaximumLength(1000);
        RuleFor(command => command.PrivacyPolicyVersion).MaximumLength(40);
    }
}
