// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Adjustments;

/// <summary>Validates the shape of <see cref="CreateStockAdjustmentCommand"/>.</summary>
internal sealed class CreateStockAdjustmentCommandValidator : AbstractValidator<CreateStockAdjustmentCommand>
{
    /// <summary>Maximum number of lines of one adjustment.</summary>
    public const int MaxLines = 500;

    /// <summary>Initializes the rules.</summary>
    public CreateStockAdjustmentCommandValidator()
    {
        RuleFor(command => command.Lines).Must(lines => lines is { Count: > 0 and <= MaxLines }).WithMessage($"between 1 and {MaxLines} lines are required");
        RuleFor(command => command.Note).MaximumLength(500);
    }
}
