// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Payments;

/// <summary>Input rules of <see cref="CompleteSaleCommand"/> that do not need the sale.</summary>
internal sealed class CompleteSaleCommandValidator : AbstractValidator<CompleteSaleCommand>
{
    /// <summary>Initializes the rules.</summary>
    public CompleteSaleCommandValidator()
    {
        RuleFor(command => command.Payments).NotNull();
        RuleFor(command => command.Note).MaximumLength(500);
        RuleForEach(command => command.Payments).ChildRules(payment =>
        {
            payment.RuleFor(item => item.MethodId).NotEqual(Guid.Empty);
            payment.RuleFor(item => item.Id).NotEqual(Guid.Empty).When(item => item.Id is not null);
            payment.RuleFor(item => item.Reference).MaximumLength(40);
            payment.RuleFor(item => item.ProviderTransactionId).MaximumLength(100);
        });
    }
}
