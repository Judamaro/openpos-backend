// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>Validates the backup settings: hour 0 to 23, retention counts from 1 to 3650, and a destination without control characters.</summary>
internal sealed class UpdateBackupSettingsCommandValidator : AbstractValidator<UpdateBackupSettingsCommand>
{
    /// <summary>Initializes a new instance of the <see cref="UpdateBackupSettingsCommandValidator" /> class.</summary>
    public UpdateBackupSettingsCommandValidator()
    {
        RuleFor(command => command.ScheduleHour).InclusiveBetween(0, 23).When(command => command.ScheduleHour is not null);
        RuleFor(command => command.RetentionDaily).InclusiveBetween(1, 3650).When(command => command.RetentionDaily is not null);
        RuleFor(command => command.RetentionWeekly).InclusiveBetween(0, 3650).When(command => command.RetentionWeekly is not null);
        RuleFor(command => command.RetentionMonthly).InclusiveBetween(0, 3650).When(command => command.RetentionMonthly is not null);
        RuleFor(command => command.DestinationPath)
            .MaximumLength(500)
            .Must(path => path is null || !path.Any(char.IsControl))
            .WithMessage("must not contain control characters");
    }
}
