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
            payment.RuleFor(item => item.Last4).Must(last4 => last4 is not null && last4.Length == 4 && last4.All(char.IsAsciiDigit))
                .When(item => item.Last4 is not null)
                .WithErrorCode("invalid")
                .WithMessage("last4 must be exactly four digits");
            payment.RuleFor(item => item.CardBrand).Must(brand => brand is not null && PaymentResolver.TryParseBrand(brand, out _))
                .When(item => item.CardBrand is not null)
                .WithErrorCode("invalid")
                .WithMessage("card_brand must be VISA, MASTERCARD, AMEX, DINERS, DISCOVER, JCB or OTHER");
        });
    }
}
