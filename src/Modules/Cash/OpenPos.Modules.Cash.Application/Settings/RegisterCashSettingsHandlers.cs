// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Domain;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Application.Settings;

public sealed record RegisterCashSettingsDto(
    Guid RegisterId,
    bool AllowSharedSession,
    bool BlindClose,
    [property: MoneyString] decimal OpeningDifferenceThreshold,
    [property: MoneyString] decimal ClosingTolerance,
    [property: MoneyString] decimal? WithdrawalApprovalThreshold)
{
    public static RegisterCashSettingsDto From(RegisterCashSettings s) =>
        new(s.RegisterId, s.AllowSharedSession, s.BlindClose, s.OpeningDifferenceThreshold, s.ClosingTolerance, s.WithdrawalApprovalThreshold);
}

public sealed record GetRegisterCashSettingsQuery(Guid RegisterId) : IQuery<RegisterCashSettingsDto>;

/// <summary>PUT: every field is replaced (absent values take their defaults), so the body always describes the whole configuration.</summary>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record SetRegisterCashSettingsCommand(
    Guid RegisterId,
    bool AllowSharedSession,
    bool BlindClose,
    decimal OpeningDifferenceThreshold,
    decimal ClosingTolerance,
    decimal? WithdrawalApprovalThreshold) : ICommand<RegisterCashSettingsDto>;

internal sealed class RegisterCashSettingsHandlers(
    IRegisterCashSettingsRepository settings,
    ICashUnitOfWork unitOfWork,
    IBranchDirectory branches,
    IAuditLog audit) :
    IQueryHandler<GetRegisterCashSettingsQuery, RegisterCashSettingsDto>,
    ICommandHandler<SetRegisterCashSettingsCommand, RegisterCashSettingsDto>
{
    public async Task<Result<RegisterCashSettingsDto>> Handle(GetRegisterCashSettingsQuery query, CancellationToken cancellationToken)
    {
        if (await branches.GetRegisterAsync(query.RegisterId, cancellationToken) is null)
        {
            return Error.NotFound("Register not found");
        }

        var stored = await settings.FindAsync(query.RegisterId, cancellationToken);
        return RegisterCashSettingsDto.From(stored ?? RegisterCashSettings.DefaultsFor(query.RegisterId));
    }

    public async Task<Result<RegisterCashSettingsDto>> Handle(SetRegisterCashSettingsCommand command, CancellationToken cancellationToken)
    {
        if (await branches.GetRegisterAsync(command.RegisterId, cancellationToken) is null)
        {
            return Error.NotFound("Register not found");
        }

        var stored = await settings.FindAsync(command.RegisterId, cancellationToken);
        var before = RegisterCashSettingsDto.From(stored ?? RegisterCashSettings.DefaultsFor(command.RegisterId));
        if (stored is null)
        {
            var created = RegisterCashSettings.Create(
                command.RegisterId,
                command.AllowSharedSession,
                command.BlindClose,
                command.OpeningDifferenceThreshold,
                command.ClosingTolerance,
                command.WithdrawalApprovalThreshold);
            if (created.IsFailure)
            {
                return created.Error;
            }

            stored = created.Value;
            settings.Add(stored);
        }
        else
        {
            var applied = stored.Apply(
                command.AllowSharedSession,
                command.BlindClose,
                command.OpeningDifferenceThreshold,
                command.ClosingTolerance,
                command.WithdrawalApprovalThreshold);
            if (applied.IsFailure)
            {
                return applied.Error;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        var after = RegisterCashSettingsDto.From(stored);
        await audit.RecordAsync(new AuditEntry("cash.register_settings.updated", "register", command.RegisterId.ToString(), Before: before, After: after), cancellationToken);
        return after;
    }
}
