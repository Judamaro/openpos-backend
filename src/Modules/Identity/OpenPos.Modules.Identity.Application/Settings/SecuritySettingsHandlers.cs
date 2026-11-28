// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Settings;

/// <summary>Gets the password and lockout policy.</summary>
public sealed record GetSecuritySettingsQuery : IQuery<SecuritySettingsDto>;

/// <summary>Handles <see cref="GetSecuritySettingsQuery" />.</summary>
/// <param name="settings">The policy repository.</param>
internal sealed class GetSecuritySettingsQueryHandler(ISecuritySettingsRepository settings) : IQueryHandler<GetSecuritySettingsQuery, SecuritySettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<SecuritySettingsDto>> Handle(GetSecuritySettingsQuery query, CancellationToken cancellationToken) =>
        SecuritySettingsDto.From(await settings.GetAsync(cancellationToken));
}

/// <summary>PUT of the password and lockout policy (SEG-03), guarded by <c>If-Match</c>.</summary>
/// <param name="ExpectedVersion">The version the client last saw.</param>
/// <param name="MinLength">The minimum password length.</param>
/// <param name="LockoutThreshold">The failed attempts that lock an account.</param>
/// <param name="LockoutWindowMinutes">The window in which failures are counted.</param>
/// <param name="LockoutDurationMinutes">The duration of the first lock.</param>
/// <param name="Require2faForAdmins">Whether administrators must use a second factor.</param>
public sealed record UpdateSecuritySettingsCommand(
    int ExpectedVersion,
    int MinLength,
    int LockoutThreshold,
    int LockoutWindowMinutes,
    int LockoutDurationMinutes,
    bool Require2faForAdmins) : ICommand<SecuritySettingsDto>;

/// <summary>Handles <see cref="UpdateSecuritySettingsCommand" />.</summary>
/// <param name="repository">The policy repository.</param>
/// <param name="unitOfWork">Flushes the changes.</param>
/// <param name="audit">The audit log.</param>
internal sealed class UpdateSecuritySettingsCommandHandler(
    ISecuritySettingsRepository repository,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit) : ICommandHandler<UpdateSecuritySettingsCommand, SecuritySettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<SecuritySettingsDto>> Handle(UpdateSecuritySettingsCommand command, CancellationToken cancellationToken)
    {
        var settings = await repository.GetAsync(cancellationToken);
        var version = settings.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = SecuritySettingsDto.From(settings);
        var result = settings.Update(command.MinLength, command.LockoutThreshold, command.LockoutWindowMinutes, command.LockoutDurationMinutes, command.Require2faForAdmins);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("settings.security.updated", "security_settings", settings.Id.ToString(), Before: before, After: SecuritySettingsDto.From(settings)),
            cancellationToken);
        return SecuritySettingsDto.From(settings);
    }
}
