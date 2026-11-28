// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>Input rules of <see cref="UpdatePrinterCommand"/>.</summary>
internal sealed class UpdatePrinterCommandValidator : AbstractValidator<UpdatePrinterCommand>
{
    /// <summary>Initializes the rules.</summary>
    public UpdatePrinterCommandValidator() =>
        RuleFor(command => command.Status)
            .Must(status => status is null || status.ToUpperInvariant() is "ACTIVE" or "DISABLED")
            .WithMessage("must be ACTIVE or DISABLED");
}
