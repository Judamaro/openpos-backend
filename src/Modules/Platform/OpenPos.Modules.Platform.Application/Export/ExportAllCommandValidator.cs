// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Export;

/// <summary>Validates the optional password of the full export: 10 to 128 characters.</summary>
internal sealed class ExportAllCommandValidator : AbstractValidator<ExportAllCommand>
{
    /// <summary>Initializes a new instance of the <see cref="ExportAllCommandValidator" /> class.</summary>
    public ExportAllCommandValidator() =>
        RuleFor(command => command.Password).Length(10, 128).When(command => !string.IsNullOrEmpty(command.Password));
}
