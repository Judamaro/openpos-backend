// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Settings;

/// <summary>Validates the shape of <see cref="UpdateBusinessSettingsCommand"/>.</summary>
internal sealed class UpdateBusinessSettingsCommandValidator : AbstractValidator<UpdateBusinessSettingsCommand>
{
    /// <summary>Initializes the rules.</summary>
    public UpdateBusinessSettingsCommandValidator() =>
        RuleFor(command => command.Patch).NotNull();
}
