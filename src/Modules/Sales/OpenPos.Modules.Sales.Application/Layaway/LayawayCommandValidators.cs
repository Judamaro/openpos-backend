// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Layaway;

/// <summary>Input rules of one payment of a request, shared by the commands that take payments.</summary>
internal sealed class PaymentRequestValidator : AbstractValidator<PaymentRequest>
{
    /// <summary>Initializes the rules.</summary>
    public PaymentRequestValidator()
    {
        RuleFor(item => item.MethodId).NotEqual(Guid.Empty);
        RuleFor(item => item.Id).NotEqual(Guid.Empty).When(item => item.Id is not null);
        RuleFor(item => item.Reference).MaximumLength(40);
        RuleFor(item => item.ProviderTransactionId).MaximumLength(100);
        RuleFor(item => item.Last4).Must(last4 => last4 is not null && last4.Length == 4 && last4.All(char.IsAsciiDigit))
            .When(item => item.Last4 is not null)
            .WithErrorCode("invalid")
            .WithMessage("last4 must be exactly four digits");
        RuleFor(item => item.CardBrand).Must(brand => brand is not null && PaymentResolver.TryParseBrand(brand, out _))
            .When(item => item.CardBrand is not null)
            .WithErrorCode("invalid")
            .WithMessage("card_brand must be VISA, MASTERCARD, AMEX, DINERS, DISCOVER, JCB or OTHER");
    }
}

/// <summary>Input rules of <see cref="StartLayawayCommand"/> that do not need the sale.</summary>
internal sealed class StartLayawayCommandValidator : AbstractValidator<StartLayawayCommand>
{
    /// <summary>Initializes the rules.</summary>
    public StartLayawayCommandValidator() => RuleForEach(command => command.Payments).SetValidator(new PaymentRequestValidator());
}

/// <summary>Input rules of <see cref="AddLayawayPaymentsCommand"/> that do not need the sale.</summary>
internal sealed class AddLayawayPaymentsCommandValidator : AbstractValidator<AddLayawayPaymentsCommand>
{
    /// <summary>Initializes the rules.</summary>
    public AddLayawayPaymentsCommandValidator() => RuleForEach(command => command.Payments).SetValidator(new PaymentRequestValidator());
}

/// <summary>Input rules of <see cref="CancelLayawayCommand"/>.</summary>
internal sealed class CancelLayawayCommandValidator : AbstractValidator<CancelLayawayCommand>
{
    /// <summary>Initializes the rules.</summary>
    public CancelLayawayCommandValidator()
    {
        RuleFor(command => command.Reason).NotEmpty().WithErrorCode("required").MaximumLength(500);
        RuleFor(command => command.RefundMethodId).NotEqual(Guid.Empty).When(command => command.RefundMethodId is not null);
    }
}
