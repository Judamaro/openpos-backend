// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.Modules.Organization.Application.Abstractions;
using OpenPos.Modules.Organization.Application.Events;
using OpenPos.Modules.Organization.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Organization.Application.Terminals;

public sealed record ListBranchesQuery : IQuery<IReadOnlyList<BranchDto>>;

public sealed record GetBranchQuery(Guid Id) : IQuery<BranchDto>;

public sealed record ListRegistersQuery(Guid? BranchId) : IQuery<IReadOnlyList<RegisterDto>>;

public sealed record GetRegisterQuery(Guid Id) : IQuery<RegisterDto>;

public sealed record ListTerminalsQuery(Guid? RegisterId) : IQuery<IReadOnlyList<TerminalDto>>;

public sealed record GetTerminalQuery(Guid Id) : IQuery<TerminalDto>;

internal sealed class OrganizationQueryHandlers(IBranchRepository branches, IRegisterRepository registers, ITerminalRepository terminals) :
    IQueryHandler<ListBranchesQuery, IReadOnlyList<BranchDto>>,
    IQueryHandler<GetBranchQuery, BranchDto>,
    IQueryHandler<ListRegistersQuery, IReadOnlyList<RegisterDto>>,
    IQueryHandler<GetRegisterQuery, RegisterDto>,
    IQueryHandler<ListTerminalsQuery, IReadOnlyList<TerminalDto>>,
    IQueryHandler<GetTerminalQuery, TerminalDto>
{
    public async Task<Result<IReadOnlyList<BranchDto>>> Handle(ListBranchesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<BranchDto>>.Success((await branches.ListAsync(cancellationToken)).Select(BranchDto.From).ToList());

    public async Task<Result<BranchDto>> Handle(GetBranchQuery query, CancellationToken cancellationToken) =>
        await branches.GetAsync(query.Id, cancellationToken) is { } branch ? BranchDto.From(branch) : Error.NotFound("Branch not found");

    public async Task<Result<IReadOnlyList<RegisterDto>>> Handle(ListRegistersQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<RegisterDto>>.Success((await registers.ListAsync(query.BranchId, cancellationToken)).Select(RegisterDto.From).ToList());

    public async Task<Result<RegisterDto>> Handle(GetRegisterQuery query, CancellationToken cancellationToken) =>
        await registers.GetAsync(query.Id, cancellationToken) is { } register ? RegisterDto.From(register) : Error.NotFound("Register not found");

    public async Task<Result<IReadOnlyList<TerminalDto>>> Handle(ListTerminalsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<TerminalDto>>.Success((await terminals.ListAsync(query.RegisterId, cancellationToken)).Select(TerminalDto.From).ToList());

    public async Task<Result<TerminalDto>> Handle(GetTerminalQuery query, CancellationToken cancellationToken) =>
        await terminals.GetAsync(query.Id, cancellationToken) is { } terminal ? TerminalDto.From(terminal) : Error.NotFound("Terminal not found");
}

/// <summary>Issues an 8-character pairing code valid for 10 minutes; only its hash is stored.</summary>
public sealed record CreatePairingCodeCommand(Guid RegisterId) : ICommand<PairingCodeDto>;

internal sealed class CreatePairingCodeCommandHandler(
    IRegisterRepository registers,
    IPairingCodeRepository codes,
    IOrganizationUnitOfWork unitOfWork,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IClock clock,
    ICurrentActor actor,
    IAuditLog audit) : ICommandHandler<CreatePairingCodeCommand, PairingCodeDto>
{
    public const int CodeLength = 8;

    public async Task<Result<PairingCodeDto>> Handle(CreatePairingCodeCommand command, CancellationToken cancellationToken)
    {
        var register = await registers.GetAsync(command.RegisterId, cancellationToken);
        if (register is null || register.Status != RegisterStatus.Active)
        {
            return Error.NotFound("Register not found");
        }

        var code = generator.GenerateCode(CodeLength);
        var entity = TerminalPairingCode.Issue(hasher.Hash(PairTerminalCommand.NormalizeCode(code)), register.Id, clock.UtcNow, actor.UserId);
        codes.Add(entity);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("terminal.pairing_code.created", "register", register.Id.ToString()), cancellationToken);
        return new PairingCodeDto(code, entity.ExpiresAt);
    }
}

/// <summary>Public: exchanges a valid pairing code for a terminal identity (device token, shown once).</summary>
public sealed record PairTerminalCommand(string Code, string Name, string? Platform) : ICommand<PairedTerminalDto>
{
    /// <summary>Codes are compared case-insensitively and ignore spaces and dashes typed by the user.</summary>
    public static string NormalizeCode(string code) =>
        new(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}

public sealed class PairTerminalCommandValidator : AbstractValidator<PairTerminalCommand>
{
    public PairTerminalCommandValidator()
    {
        RuleFor(c => c.Code).NotEmpty().MaximumLength(32);
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        RuleFor(c => c.Platform).MaximumLength(50);
    }
}

internal sealed class PairTerminalCommandHandler(
    IPairingCodeRepository codes,
    IRegisterRepository registers,
    ITerminalRepository terminals,
    IOrganizationUnitOfWork unitOfWork,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IClock clock,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<PairTerminalCommand, PairedTerminalDto>
{
    public async Task<Result<PairedTerminalDto>> Handle(PairTerminalCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var registerId = await codes.TryConsumeAsync(hasher.Hash(PairTerminalCommand.NormalizeCode(command.Code)), now, cancellationToken);
        var register = registerId is null ? null : await registers.GetAsync(registerId.Value, cancellationToken);
        if (register is null || register.Status != RegisterStatus.Active)
        {
            return Error.From(ErrorCodes.PairingCodeInvalid, detail: "The pairing code is invalid, expired or already used");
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

/// <summary>Revokes the device token and every auth session of the terminal (CFG-04).</summary>
public sealed record RevokeTerminalCommand(Guid TerminalId) : ICommand<TerminalDto>;

internal sealed class RevokeTerminalCommandHandler(
    ITerminalRepository terminals,
    IRegisterRepository registers,
    IOrganizationUnitOfWork unitOfWork,
    ISessionRevocation sessions,
    IClock clock,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<RevokeTerminalCommand, TerminalDto>
{
    public async Task<Result<TerminalDto>> Handle(RevokeTerminalCommand command, CancellationToken cancellationToken)
    {
        var terminal = await terminals.GetAsync(command.TerminalId, cancellationToken);
        if (terminal is null)
        {
            return Error.NotFound("Terminal not found");
        }

        var register = await registers.GetAsync(terminal.RegisterId, cancellationToken);
        if (terminal.Revoke(clock.UtcNow))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            var revoked = await sessions.RevokeTerminalSessionsAsync(terminal.Id, cancellationToken);
            await audit.RecordAsync(
                new AuditEntry("terminal.revoked", "terminal", terminal.Id.ToString(), After: new { terminal.Name, sessions_revoked = revoked }, TerminalId: terminal.Id),
                cancellationToken);
            await events.PublishAsync(
                new TerminalRevoked(terminal.Id, terminal.RegisterId, register?.BranchId ?? Guid.Empty, terminal.Name, revoked),
                register?.BranchId,
                cancellationToken);
        }

        return TerminalDto.From(terminal);
    }
}

/// <summary>Public (authenticated by its device token): the terminal reports it is alive.</summary>
public sealed record TerminalHeartbeatCommand(string? DeviceToken, string? AppVersion) : ICommand<HeartbeatDto>;

internal sealed class TerminalHeartbeatCommandHandler(
    ITerminalRepository terminals,
    IRegisterRepository registers,
    IOrganizationUnitOfWork unitOfWork,
    ITokenHasher hasher,
    IClock clock) : ICommandHandler<TerminalHeartbeatCommand, HeartbeatDto>
{
    public async Task<Result<HeartbeatDto>> Handle(TerminalHeartbeatCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.DeviceToken))
        {
            return Error.From(ErrorCodes.Unauthenticated, detail: "X-Device-Token is required");
        }

        var terminal = await terminals.FindByTokenHashAsync(hasher.Hash(command.DeviceToken), cancellationToken);
        if (terminal is null)
        {
            return Error.From(ErrorCodes.Unauthenticated, detail: "Unknown device token");
        }

        var now = clock.UtcNow;
        var result = terminal.Heartbeat(now, command.AppVersion);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var register = await registers.GetAsync(terminal.RegisterId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new HeartbeatDto(now, terminal.Id, terminal.RegisterId, register?.BranchId ?? Guid.Empty);
    }
}
