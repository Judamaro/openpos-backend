// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Terminals;

/// <summary>Handler of <see cref="CreatePairingCodeCommand"/>.</summary>
/// <param name="registers">Register repository.</param>
/// <param name="branches">Branch repository.</param>
/// <param name="codes">Pairing code repository.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="generator">Generates the random code.</param>
/// <param name="hasher">Hashes the code before it is stored.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="actor">The current caller.</param>
/// <param name="audit">Audit log.</param>
internal sealed class CreatePairingCodeCommandHandler(
    IRegisterRepository registers,
    IBranchRepository branches,
    IPairingCodeRepository codes,
    IOrganizationUnitOfWork unitOfWork,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IClock clock,
    ICurrentActor actor,
    IAuditLog audit) : ICommandHandler<CreatePairingCodeCommand, PairingCodeDto>
{
    /// <summary>Length of the generated pairing code.</summary>
    public const int CodeLength = 8;

    /// <inheritdoc />
    public async Task<Result<PairingCodeDto>> Handle(CreatePairingCodeCommand command, CancellationToken cancellationToken)
    {
        var register = await registers.GetAsync(command.RegisterId, cancellationToken);
        if (register is null)
        {
            return RegisterErrors.NotFound();
        }

        var branch = await branches.GetAsync(register.BranchId, cancellationToken);
        if (register.Status != RegisterStatus.Active || branch?.Status != BranchStatus.Active)
        {
            return RegisterErrors.Inactive();
        }

        var code = generator.GenerateCode(CodeLength);
        var entity = TerminalPairingCode.Issue(hasher.Hash(PairTerminalCommand.NormalizeCode(code)), register.Id, clock.UtcNow, actor.UserId);
        codes.Add(entity);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("terminal.pairing_code.created", "register", register.Id.ToString()), cancellationToken);
        return new PairingCodeDto(code, entity.ExpiresAt);
    }
}

/// <summary>Handler of <see cref="PairTerminalCommand"/>.</summary>
/// <param name="codes">Pairing code repository.</param>
/// <param name="registers">Register repository.</param>
/// <param name="branches">Branch repository.</param>
/// <param name="terminals">Terminal repository.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="generator">Generates the device token.</param>
/// <param name="hasher">Hashes codes and tokens.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class PairTerminalCommandHandler(
    IPairingCodeRepository codes,
    IRegisterRepository registers,
    IBranchRepository branches,
    ITerminalRepository terminals,
    IOrganizationUnitOfWork unitOfWork,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IClock clock,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<PairTerminalCommand, PairedTerminalDto>
{
    /// <inheritdoc />
    public async Task<Result<PairedTerminalDto>> Handle(PairTerminalCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var registerId = await codes.TryConsumeAsync(hasher.Hash(PairTerminalCommand.NormalizeCode(command.Code)), now, cancellationToken);
        if (registerId is not null)
        {
            // First lock of the order register-terminals advisory lock, terminal rows, register row (see DeactivateRegister): the register is read, and the
            // terminal inserted, while a deactivation cannot be between its scan of the terminals and their revocation.
            await registers.LockTerminalsAsync(registerId.Value, cancellationToken);
        }

        var register = registerId is null ? null : await registers.GetAsync(registerId.Value, cancellationToken);
        var branch = register is null ? null : await branches.GetAsync(register.BranchId, cancellationToken);
        if (register is null || register.Status != RegisterStatus.Active || branch?.Status != BranchStatus.Active)
        {
            return TerminalErrors.PairingCodeInvalid();
        }

        var deviceToken = generator.GenerateToken(32);
        var terminal = Terminal.Pair(register.Id, command.Name, command.Platform ?? "unknown", hasher.Hash(deviceToken), now);
        terminals.Add(terminal);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "terminal.paired",
                "terminal",
                terminal.Id.ToString(),
                After: new { terminal.Name, terminal.Platform, register_id = register.Id },
                TerminalId: terminal.Id,
                BranchId: register.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new TerminalPaired(terminal.Id, register.Id, register.BranchId, terminal.Name, terminal.Platform),
            register.BranchId,
            cancellationToken);
        return new PairedTerminalDto(terminal.Id, deviceToken, register.Id, register.BranchId);
    }
}

/// <summary>Handler of <see cref="RevokeTerminalCommand"/>.</summary>
/// <param name="terminals">Terminal repository.</param>
/// <param name="registers">Register repository.</param>
/// <param name="revoker">Revokes the terminal with its side effects.</param>
internal sealed class RevokeTerminalCommandHandler(
    ITerminalRepository terminals,
    IRegisterRepository registers,
    TerminalRevoker revoker) : ICommandHandler<RevokeTerminalCommand, TerminalDto>
{
    /// <inheritdoc />
    public async Task<Result<TerminalDto>> Handle(RevokeTerminalCommand command, CancellationToken cancellationToken)
    {
        var terminal = await terminals.GetAsync(command.TerminalId, cancellationToken);
        if (terminal is null)
        {
            return TerminalErrors.NotFound();
        }

        var register = await registers.GetAsync(terminal.RegisterId, cancellationToken);
        await revoker.RevokeAsync([terminal], register?.BranchId ?? Guid.Empty, cancellationToken);
        return TerminalDto.From(terminal);
    }
}

/// <summary>Handler of <see cref="RenameTerminalCommand"/>.</summary>
/// <param name="terminals">Terminal repository.</param>
/// <param name="registers">Register repository.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="audit">Audit log.</param>
internal sealed class RenameTerminalCommandHandler(
    ITerminalRepository terminals,
    IRegisterRepository registers,
    IOrganizationUnitOfWork unitOfWork,
    IAuditLog audit) : ICommandHandler<RenameTerminalCommand, TerminalDto>
{
    /// <inheritdoc />
    public async Task<Result<TerminalDto>> Handle(RenameTerminalCommand command, CancellationToken cancellationToken)
    {
        var terminal = await terminals.GetAsync(command.TerminalId, cancellationToken);
        if (terminal is null)
        {
            return TerminalErrors.NotFound();
        }

        var versionCheck = terminal.EnsureVersion(command.ExpectedVersion);
        if (versionCheck.IsFailure)
        {
            return versionCheck.Error;
        }

        var previous = terminal.Name;
        var renamed = terminal.Rename(command.Name);
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        if (renamed.Value)
        {
            unitOfWork.SetExpectedVersion(terminal, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            var register = await registers.GetAsync(terminal.RegisterId, cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "terminal.renamed",
                    "terminal",
                    terminal.Id.ToString(),
                    Before: new { name = previous },
                    After: new { name = terminal.Name },
                    TerminalId: terminal.Id,
                    BranchId: register?.BranchId),
                cancellationToken);
        }

        return TerminalDto.From(terminal);
    }
}

/// <summary>Handler of <see cref="TerminalHeartbeatCommand"/>.</summary>
/// <param name="terminals">Terminal repository.</param>
/// <param name="registers">Register repository.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="hasher">Hashes the device token.</param>
/// <param name="clock">Source of the current instant.</param>
internal sealed class TerminalHeartbeatCommandHandler(
    ITerminalRepository terminals,
    IRegisterRepository registers,
    IOrganizationUnitOfWork unitOfWork,
    ITokenHasher hasher,
    IClock clock) : ICommandHandler<TerminalHeartbeatCommand, HeartbeatDto>
{
    /// <inheritdoc />
    public async Task<Result<HeartbeatDto>> Handle(TerminalHeartbeatCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.DeviceToken))
        {
            return TerminalErrors.DeviceTokenRequired();
        }

        var terminal = await terminals.FindByTokenHashAsync(hasher.Hash(command.DeviceToken), cancellationToken);
        if (terminal is null)
        {
            return TerminalErrors.UnknownDeviceToken();
        }

        var now = clock.UtcNow;
        var result = terminal.Heartbeat(now, command.AppVersion, command.Report);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var register = await registers.GetAsync(terminal.RegisterId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new HeartbeatDto(now, terminal.Id, terminal.RegisterId, register?.BranchId ?? Guid.Empty, terminal.ClockSkewMs);
    }
}
