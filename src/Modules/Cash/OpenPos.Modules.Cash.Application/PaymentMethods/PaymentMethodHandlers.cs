// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Application.PaymentMethods;

public sealed record PaymentMethodDto(
    Guid Id,
    string Code,
    string Name,
    PaymentKind Kind,
    bool RequiresReference,
    bool OpensDrawer,
    string? PluginProvider,
    int SortOrder,
    PaymentMethodStatus Status,
    IReadOnlyList<Guid>? BranchIds,
    int Version) : IVersioned
{
    public static PaymentMethodDto From(PaymentMethod m) =>
        new(m.Id, m.Code, m.Name, m.Kind, m.RequiresReference, m.OpensDrawer, m.PluginProvider, m.SortOrder, m.Status, m.BranchIds, m.Version);
}

/// <summary>GET /payment-methods: the methods the POS offers (<c>active=true</c>) or all of them for the settings screen.</summary>
public sealed record ListPaymentMethodsQuery(bool? Active, Guid? BranchId) : IQuery<IReadOnlyList<PaymentMethodDto>>;

public sealed record GetPaymentMethodQuery(Guid Id) : IQuery<PaymentMethodDto>;

[Audited(PermissionCodes.SettingsPaymentsManage)]
public sealed record CreatePaymentMethodCommand(
    Guid? Id,
    string? Code,
    string? Name,
    PaymentKind Kind,
    bool RequiresReference,
    bool OpensDrawer,
    string? PluginProvider,
    int SortOrder,
    IReadOnlyList<Guid>? BranchIds) : ICommand<PaymentMethodDto>;

[Audited(PermissionCodes.SettingsPaymentsManage)]
public sealed record UpdatePaymentMethodCommand(Guid Id, int ExpectedVersion, PaymentMethodPatch Patch) : ICommand<PaymentMethodDto>;

/// <summary>Deletes a method that no ledger line references; a used one can only be deactivated (INVALID_STATE).</summary>
[Audited(PermissionCodes.SettingsPaymentsManage)]
public sealed record DeletePaymentMethodCommand(Guid Id) : ICommand;

public sealed class CreatePaymentMethodCommandValidator : AbstractValidator<CreatePaymentMethodCommand>
{
    public CreatePaymentMethodCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.PluginProvider).MaximumLength(60);
    }
}

internal sealed class PaymentMethodHandlers(IPaymentMethodRepository methods, ICashUnitOfWork unitOfWork, IAuditLog audit) :
    IQueryHandler<ListPaymentMethodsQuery, IReadOnlyList<PaymentMethodDto>>,
    IQueryHandler<GetPaymentMethodQuery, PaymentMethodDto>,
    ICommandHandler<CreatePaymentMethodCommand, PaymentMethodDto>,
    ICommandHandler<UpdatePaymentMethodCommand, PaymentMethodDto>,
    ICommandHandler<DeletePaymentMethodCommand>
{
    public async Task<Result<IReadOnlyList<PaymentMethodDto>>> Handle(ListPaymentMethodsQuery query, CancellationToken cancellationToken)
    {
        var list = await methods.ListAsync(query.Active, query.BranchId, cancellationToken);
        return Result<IReadOnlyList<PaymentMethodDto>>.Success([.. list.Select(PaymentMethodDto.From)]);
    }

    public async Task<Result<PaymentMethodDto>> Handle(GetPaymentMethodQuery query, CancellationToken cancellationToken) =>
        await methods.GetAsync(query.Id, cancellationToken) is { } method ? PaymentMethodDto.From(method) : Error.NotFound("Payment method not found");

    public async Task<Result<PaymentMethodDto>> Handle(CreatePaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var created = PaymentMethod.Create(command.Id, command.Code, command.Name, command.Kind, command.RequiresReference, command.OpensDrawer, command.PluginProvider, command.SortOrder, command.BranchIds);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var method = created.Value;
        if (await methods.CodeExistsAsync(method.Code, null, cancellationToken))
        {
            return Error.From(ErrorCodes.CodeTaken, detail: $"The code '{method.Code}' is already used by another payment method");
        }

        if (command.Id is { } requestedId && await methods.GetAsync(requestedId, cancellationToken) is not null)
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        methods.Add(method);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("cash.payment_method.created", "payment_method", method.Id.ToString(), After: PaymentMethodDto.From(method)), cancellationToken);
        return PaymentMethodDto.From(method);
    }

    public async Task<Result<PaymentMethodDto>> Handle(UpdatePaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var method = await methods.GetAsync(command.Id, cancellationToken);
        if (method is null)
        {
            return Error.NotFound("Payment method not found");
        }

        var version = method.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = PaymentMethodDto.From(method);
        var changed = method.Update(command.Patch);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (changed.Value.Count == 0)
        {
            return before;
        }

        // The drawer needs a cash method to exist: the last active CASH method cannot be changed away from CASH or deactivated.
        if (before.Kind == PaymentKind.Cash && before.Status == PaymentMethodStatus.Active
            && (method.Kind != PaymentKind.Cash || !method.IsActive)
            && await methods.CountOtherActiveCashMethodsAsync(method.Id, cancellationToken) == 0)
        {
            unitOfWork.DiscardChanges();
            return Error.From(ErrorCodes.InvalidState, detail: "At least one active CASH payment method must remain");
        }

        unitOfWork.SetExpectedVersion(method, command.ExpectedVersion);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var after = PaymentMethodDto.From(method);
        await audit.RecordAsync(new AuditEntry("cash.payment_method.updated", "payment_method", method.Id.ToString(), Before: before, After: after), cancellationToken);
        return after;
    }

    public async Task<Result> Handle(DeletePaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var method = await methods.GetAsync(command.Id, cancellationToken);
        if (method is null)
        {
            return Error.NotFound("Payment method not found");
        }

        if (await methods.IsUsedAsync(method.Id, cancellationToken))
        {
            return Error.From(ErrorCodes.InvalidState, detail: "The method has recorded payments: deactivate it instead of deleting it");
        }

        if (method.Kind == PaymentKind.Cash && method.IsActive && await methods.CountOtherActiveCashMethodsAsync(method.Id, cancellationToken) == 0)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "At least one active CASH payment method must remain");
        }

        methods.Remove(method);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("cash.payment_method.deleted", "payment_method", method.Id.ToString(), Before: PaymentMethodDto.From(method)), cancellationToken);
        return Result.Success();
    }
}
