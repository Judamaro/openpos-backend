// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>Input rules of <see cref="VoidSaleCommand"/>; the reason itself is checked by the handler (VOID_REASON_REQUIRED is a 422).</summary>
internal sealed class VoidSaleCommandValidator : AbstractValidator<VoidSaleCommand>
{
    /// <summary>Initializes the rules.</summary>
    public VoidSaleCommandValidator()
    {
        RuleFor(command => command.Note).MaximumLength(500);
        RuleFor(command => command.ReasonCode).MaximumLength(40);
    }
}
