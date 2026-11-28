// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Terminals;

/// <summary>Validates the shape of <see cref="PairTerminalCommand"/>.</summary>
internal sealed class PairTerminalCommandValidator : AbstractValidator<PairTerminalCommand>
{
    /// <summary>Initializes the rules.</summary>
    public PairTerminalCommandValidator()
    {
        RuleFor(command => command.Code).NotEmpty().MaximumLength(32);
        RuleFor(command => command.Name).NotEmpty().MaximumLength(100);
        RuleFor(command => command.Platform).MaximumLength(50);
    }
}
