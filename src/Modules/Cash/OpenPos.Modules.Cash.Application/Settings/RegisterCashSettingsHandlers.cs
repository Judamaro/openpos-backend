// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Settings;

/// <summary>Cash settings of a register as the API returns them.</summary>
/// <param name="RegisterId">Register identifier.</param>
/// <param name="AllowSharedSession">Whether several cashiers may share a session of the register.</param>
/// <param name="BlindClose">Whether the expected amounts stay hidden until the session closes.</param>
/// <param name="OpeningDifferenceThreshold">Opening-float difference that needs a note.</param>
/// <param name="ClosingTolerance">Largest closing difference accepted without approval.</param>
/// <param name="WithdrawalApprovalThreshold">Withdrawal amount above which a supervisor must approve; null means never.</param>
/// <param name="Version">Optimistic-concurrency version (the <c>ETag</c>); 0 while nothing is stored.</param>
public sealed record RegisterCashSettingsDto(
    Guid RegisterId,
    bool AllowSharedSession,
    bool BlindClose,
    [property: MoneyString] decimal OpeningDifferenceThreshold,
    [property: MoneyString] decimal ClosingTolerance,
    [property: MoneyString] decimal? WithdrawalApprovalThreshold,
    int Version) : IVersioned
{
    /// <summary>Maps the entity to its DTO.</summary>
    /// <param name="s">The s.</param>
    /// <returns>The DTO.</returns>
    public static RegisterCashSettingsDto From(RegisterCashSettings s) =>
        new(s.RegisterId, s.AllowSharedSession, s.BlindClose, s.OpeningDifferenceThreshold, s.ClosingTolerance, s.WithdrawalApprovalThreshold, s.Version);
}

/// <summary>GET /registers/{id}/cash-settings: the cash settings of a register (defaults when none were stored).</summary>
/// <param name="RegisterId">Register identifier.</param>
public sealed record GetRegisterCashSettingsQuery(Guid RegisterId) : IQuery<RegisterCashSettingsDto>;

/// <summary>PUT: every field is replaced (absent values take their defaults), so the body always describes the whole configuration.</summary>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record SetRegisterCashSettingsCommand(
    Guid RegisterId,
    bool AllowSharedSession,
    bool BlindClose,
    decimal OpeningDifferenceThreshold,
    decimal ClosingTolerance,
    decimal? WithdrawalApprovalThreshold,
    int ExpectedVersion) : ICommand<RegisterCashSettingsDto>;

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
        var current = stored ?? RegisterCashSettings.DefaultsFor(command.RegisterId);
        var version = current.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = RegisterCashSettingsDto.From(current);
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
        var after = RegisterCashSettingsDto.From(stored) with { Version = command.ExpectedVersion + 1 };
        await audit.RecordAsync(new AuditEntry("cash.register_settings.updated", "register", command.RegisterId.ToString(), Before: before, After: after), cancellationToken);
        return after;
    }
}
