// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Application.Settings;

public sealed record GetSecuritySettingsQuery : IQuery<SecuritySettingsDto>;

internal sealed class GetSecuritySettingsQueryHandler(ISecuritySettingsRepository settings) : IQueryHandler<GetSecuritySettingsQuery, SecuritySettingsDto>
{
    public async Task<Result<SecuritySettingsDto>> Handle(GetSecuritySettingsQuery query, CancellationToken cancellationToken) =>
        SecuritySettingsDto.From(await settings.GetAsync(cancellationToken));
}

/// <summary>PUT of the password and lockout policy (SEG-03), guarded by <c>If-Match</c>.</summary>
public sealed record UpdateSecuritySettingsCommand(
    int ExpectedVersion,
    int MinLength,
    int LockoutThreshold,
    int LockoutWindowMinutes,
    int LockoutDurationMinutes,
    bool Require2faForAdmins) : ICommand<SecuritySettingsDto>;

internal sealed class UpdateSecuritySettingsCommandHandler(
    ISecuritySettingsRepository repository,
    IIdentityUnitOfWork unitOfWork,
    IAuditLog audit) : ICommandHandler<UpdateSecuritySettingsCommand, SecuritySettingsDto>
{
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
