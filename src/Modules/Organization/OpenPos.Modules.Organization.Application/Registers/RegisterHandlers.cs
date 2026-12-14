// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Registers;

/// <summary>Handlers of the register commands (CFG-04): every mutation is audited and publishes its integration event.</summary>
/// <param name="registers">Register repository.</param>
/// <param name="branches">Branch repository.</param>
/// <param name="terminals">Terminal repository.</param>
/// <param name="revoker">Revokes the terminals of a deactivated register.</param>
/// <param name="probe">Tells whether the register has an open cash session.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class RegisterHandlers(
    IRegisterRepository registers,
    IBranchRepository branches,
    ITerminalRepository terminals,
    TerminalRevoker revoker,
    ICashSessionProbe probe,
    IOrganizationUnitOfWork unitOfWork,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<CreateRegisterCommand, RegisterDto>,
    ICommandHandler<UpdateRegisterCommand, RegisterDto>,
    ICommandHandler<DeactivateRegisterCommand, RegisterDto>,
    ICommandHandler<ActivateRegisterCommand, RegisterDto>
{
    /// <inheritdoc />
    public async Task<Result<RegisterDto>> Handle(CreateRegisterCommand command, CancellationToken cancellationToken)
    {
        // Shared lock on the branch row: a concurrent branch deactivation waits for this register (and then refuses with BRANCH_HAS_ACTIVE_REGISTERS).
        await branches.LockAsync(command.BranchId, exclusive: false, cancellationToken);
        var branch = await branches.GetAsync(command.BranchId, cancellationToken);
        if (branch is null)
        {
            return BranchErrors.NotFound();
        }

        var created = Register.CreateIn(branch, command.Code, command.Name, command.TicketPrefix, command.NextTicketNumber, command.DefaultPrinterId);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var register = created.Value;
        if (await registers.CodeExistsAsync(branch.Id, register.Code, cancellationToken))
        {
            return RegisterErrors.CodeTaken();
        }

        if (await registers.TicketPrefixExistsAsync(register.TicketPrefix, null, cancellationToken))
        {
            return RegisterErrors.TicketPrefixTaken();
        }

        registers.Add(register);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var dto = RegisterDto.From(register);
        await audit.RecordAsync(new AuditEntry("register.created", "register", register.Id.ToString(), After: dto, BranchId: branch.Id), cancellationToken);
        await events.PublishAsync(
            new RegisterCreated(register.Id, branch.Id, register.Code, register.Name, register.TicketPrefix, register.NextTicketNumber),
            branch.Id,
            cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<RegisterDto>> Handle(UpdateRegisterCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var register = loaded.Value;
        var previousPrefix = register.TicketPrefix;
        var changes = register.Update(command.Patch);
        if (changes.IsFailure)
        {
            return changes.Error;
        }

        if (changes.Value.Count == 0)
        {
            return RegisterDto.From(register);
        }

        if (changes.Value.Any(change => change.Field == "ticket_prefix") && await registers.TicketPrefixExistsAsync(register.TicketPrefix, register.Id, cancellationToken))
        {
            return RegisterErrors.TicketPrefixTaken();
        }

        if (!string.Equals(previousPrefix, register.TicketPrefix, StringComparison.Ordinal))
        {
            await registers.RetirePrefixAsync(register.Id, previousPrefix, register.TicketPrefix, clock.UtcNow, cancellationToken);
        }

        unitOfWork.SetExpectedVersion(register, command.ExpectedVersion);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // next_ticket_number (old and new value) travels in the Before/After of the entry like any other changed field.
        await audit.RecordAsync(
            new AuditEntry(
                "register.updated",
                "register",
                register.Id.ToString(),
                Before: changes.Value.ToDictionary(change => change.Field, change => change.Old),
                After: changes.Value.ToDictionary(change => change.Field, change => change.New),
                BranchId: register.BranchId),
            cancellationToken);
        await events.PublishAsync(new RegisterUpdated(register.Id, register.BranchId, register.Code, changes.Value), register.BranchId, cancellationToken);
        return RegisterDto.From(register);
    }

    /// <inheritdoc />
    public async Task<Result<RegisterDto>> Handle(DeactivateRegisterCommand command, CancellationToken cancellationToken)
    {
        // Lock order (ADR 0017 section 12): the register-terminals advisory lock, then the terminal rows, then the register row. The terminal rows go before
        // the register row, as in a push operation (terminal FOR SHARE, then the ticket number under the register FOR UPDATE); the opposite order deadlocks.
        // Pairing takes the advisory lock first too, so no terminal can appear between the scan of the terminals and their revocation: one paired before
        // is locked and revoked here, one paired after finds the register inactive.
        await registers.LockTerminalsAsync(command.Id, cancellationToken);
        await terminals.LockActiveOfRegisterAsync(command.Id, cancellationToken);

        // Serializes with the opening of a cash session on the register: the opener takes FOR SHARE on the same row, so either the
        // probe below sees its session or the opener sees the register inactive.
        await registers.LockAsync(command.Id, cancellationToken);
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var register = loaded.Value;
        var deactivated = register.Deactivate(await probe.HasActiveSessionAsync(register.Id, cancellationToken));
        if (deactivated.IsFailure)
        {
            return deactivated.Error;
        }

        if (deactivated.Value)
        {
            unitOfWork.SetExpectedVersion(register, command.ExpectedVersion);
            var revoked = await revoker.RevokeAsync(await terminals.ListActiveOfRegisterAsync(register.Id, cancellationToken), register.BranchId, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "register.deactivated",
                    "register",
                    register.Id.ToString(),
                    Before: new { status = RegisterStatus.Active },
                    After: new { status = register.Status, terminals_revoked = revoked },
                    BranchId: register.BranchId),
                cancellationToken);
            await events.PublishAsync(new RegisterDeactivated(register.Id, register.BranchId, register.Code, revoked), register.BranchId, cancellationToken);
        }

        return RegisterDto.From(register);
    }

    /// <inheritdoc />
    public async Task<Result<RegisterDto>> Handle(ActivateRegisterCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var register = loaded.Value;
        await branches.LockAsync(register.BranchId, exclusive: false, cancellationToken);
        var branch = await branches.GetAsync(register.BranchId, cancellationToken);
        var activated = register.Activate(branch!);
        if (activated.IsFailure)
        {
            return activated.Error;
        }

        if (activated.Value)
        {
            unitOfWork.SetExpectedVersion(register, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry("register.activated", "register", register.Id.ToString(), Before: new { status = RegisterStatus.Inactive }, After: new { status = register.Status }, BranchId: register.BranchId),
                cancellationToken);
            await events.PublishAsync(new RegisterActivated(register.Id, register.BranchId, register.Code), register.BranchId, cancellationToken);
        }

        return RegisterDto.From(register);
    }

    private async Task<Result<Register>> LoadAsync(Guid id, int expectedVersion, CancellationToken cancellationToken)
    {
        var register = await registers.GetAsync(id, cancellationToken);
        if (register is null)
        {
            return RegisterErrors.NotFound();
        }

        var versionCheck = register.EnsureVersion(expectedVersion);
        return versionCheck.IsFailure ? versionCheck.Error : register;
    }
}
