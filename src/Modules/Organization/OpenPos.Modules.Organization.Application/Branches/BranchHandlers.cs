// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Branches;

/// <summary>Handlers of the branch commands (CFG-04): every mutation is audited and publishes its integration event.</summary>
/// <param name="branches">Branch repository.</param>
/// <param name="registers">Register repository.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class BranchHandlers(
    IBranchRepository branches,
    IRegisterRepository registers,
    IOrganizationUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<CreateBranchCommand, BranchDto>,
    ICommandHandler<UpdateBranchCommand, BranchDto>,
    ICommandHandler<DeactivateBranchCommand, BranchDto>,
    ICommandHandler<ActivateBranchCommand, BranchDto>,
    ICommandHandler<MakeMainBranchCommand, BranchDto>
{
    /// <inheritdoc />
    public async Task<Result<BranchDto>> Handle(CreateBranchCommand command, CancellationToken cancellationToken)
    {
        var created = Branch.Create(command.Code, command.Name, command.Address, command.Phone, command.Timezone, command.FiscalEstablishmentCode);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var branch = created.Value;
        if (await branches.CodeExistsAsync(branch.Code, cancellationToken))
        {
            return BranchErrors.CodeTaken();
        }

        branches.Add(branch);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var dto = BranchDto.From(branch);
        await audit.RecordAsync(new AuditEntry("branch.created", "branch", branch.Id.ToString(), After: dto, BranchId: branch.Id), cancellationToken);
        await events.PublishAsync(new BranchCreated(branch.Id, branch.Code, branch.Name, branch.Timezone, branch.FiscalEstablishmentCode), branch.Id, cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<BranchDto>> Handle(UpdateBranchCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var branch = loaded.Value;
        var changes = branch.Update(command.Patch);
        if (changes.IsFailure)
        {
            return changes.Error;
        }

        if (changes.Value.Count == 0)
        {
            return BranchDto.From(branch);
        }

        unitOfWork.SetExpectedVersion(branch, command.ExpectedVersion);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "branch.updated",
                "branch",
                branch.Id.ToString(),
                Before: changes.Value.ToDictionary(change => change.Field, change => change.Old),
                After: changes.Value.ToDictionary(change => change.Field, change => change.New),
                BranchId: branch.Id),
            cancellationToken);
        await events.PublishAsync(new BranchUpdated(branch.Id, branch.Code, changes.Value), branch.Id, cancellationToken);
        return BranchDto.From(branch);
    }

    /// <inheritdoc />
    public async Task<Result<BranchDto>> Handle(DeactivateBranchCommand command, CancellationToken cancellationToken)
    {
        // Serializes with the creation and reactivation of registers of the branch (they take the same row FOR SHARE): either the check below
        // sees the new active register or the register sees the branch inactive; an inactive branch never keeps an active register.
        await branches.LockAsync(command.Id, exclusive: true, cancellationToken);
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var branch = loaded.Value;
        var deactivated = branch.Deactivate(await registers.HasActiveInBranchAsync(branch.Id, cancellationToken));
        if (deactivated.IsFailure)
        {
            return deactivated.Error;
        }

        if (deactivated.Value)
        {
            unitOfWork.SetExpectedVersion(branch, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry("branch.deactivated", "branch", branch.Id.ToString(), Before: new { status = BranchStatus.Active }, After: new { status = branch.Status }, BranchId: branch.Id),
                cancellationToken);
            await events.PublishAsync(new BranchDeactivated(branch.Id, branch.Code), branch.Id, cancellationToken);
        }

        return BranchDto.From(branch);
    }

    /// <inheritdoc />
    public async Task<Result<BranchDto>> Handle(ActivateBranchCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var branch = loaded.Value;
        if (branch.Activate())
        {
            unitOfWork.SetExpectedVersion(branch, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry("branch.activated", "branch", branch.Id.ToString(), Before: new { status = BranchStatus.Inactive }, After: new { status = branch.Status }, BranchId: branch.Id),
                cancellationToken);
            await events.PublishAsync(new BranchActivated(branch.Id, branch.Code), branch.Id, cancellationToken);
        }

        return BranchDto.From(branch);
    }

    /// <inheritdoc />
    public async Task<Result<BranchDto>> Handle(MakeMainBranchCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var branch = loaded.Value;
        var eligible = branch.CanBeMain();
        if (eligible.IsFailure)
        {
            return eligible.Error;
        }

        if (branch.IsMain)
        {
            return BranchDto.From(branch);
        }

        // The unique index allows one main branch, so the old flag is cleared and saved before the new one is set.
        var previous = await branches.GetMainAsync(cancellationToken);
        previous?.Demote();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        branch.MakeMain();
        unitOfWork.SetExpectedVersion(branch, command.ExpectedVersion);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.RecordAsync(
            new AuditEntry(
                "branch.made_main",
                "branch",
                branch.Id.ToString(),
                Before: new { previous_main_id = previous?.Id },
                After: new { is_main = true },
                BranchId: branch.Id),
            cancellationToken);
        if (previous is not null)
        {
            await events.PublishAsync(new BranchUpdated(previous.Id, previous.Code, [new FieldChange("is_main", true, false)]), previous.Id, cancellationToken);
        }

        await events.PublishAsync(new BranchUpdated(branch.Id, branch.Code, [new FieldChange("is_main", false, true)]), branch.Id, cancellationToken);
        return BranchDto.From(branch);
    }

    private async Task<Result<Branch>> LoadAsync(Guid id, int expectedVersion, CancellationToken cancellationToken)
    {
        var branch = await branches.GetAsync(id, cancellationToken);
        if (branch is null)
        {
            return BranchErrors.NotFound();
        }

        var versionCheck = branch.EnsureVersion(expectedVersion);
        return versionCheck.IsFailure ? versionCheck.Error : branch;
    }
}
