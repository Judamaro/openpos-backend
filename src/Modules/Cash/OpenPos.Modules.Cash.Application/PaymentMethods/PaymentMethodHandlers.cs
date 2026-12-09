// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.PaymentMethods;

/// <summary>A payment method as the API returns it.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Code">Unique code of the method.</param>
/// <param name="Name">Name.</param>
/// <param name="Kind">Kind of payment (cash, card...).</param>
/// <param name="RequiresReference">Whether a payment reference must be captured.</param>
/// <param name="OpensDrawer">Whether paying with it opens the cash drawer.</param>
/// <param name="PluginProvider">Plugin that processes the payments of the method, when any.</param>
/// <param name="SortOrder">Position in the POS.</param>
/// <param name="Status">Lifecycle status.</param>
/// <param name="BranchIds">Branches where the method is offered; null means every branch.</param>
/// <param name="Version">Row version for optimistic concurrency.</param>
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
    /// <summary>Maps the entity to its DTO.</summary>
    /// <param name="m">The m.</param>
    /// <returns>The DTO.</returns>
    public static PaymentMethodDto From(PaymentMethod m) =>
        new(m.Id, m.Code, m.Name, m.Kind, m.RequiresReference, m.OpensDrawer, m.PluginProvider, m.SortOrder, m.Status, m.BranchIds, m.Version);
}

/// <summary>GET /payment-methods: the methods the POS offers (<c>active=true</c>) or all of them for the settings screen.</summary>
public sealed record ListPaymentMethodsQuery(bool? Active, Guid? BranchId) : IQuery<IReadOnlyList<PaymentMethodDto>>;

/// <summary>GET /payment-methods/{id}: one payment method.</summary>
/// <param name="Id">Identifier.</param>
public sealed record GetPaymentMethodQuery(Guid Id) : IQuery<PaymentMethodDto>;

/// <summary>POST /payment-methods: creates a payment method (CAJ-05).</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Code">Unique code of the method.</param>
/// <param name="Name">Name.</param>
/// <param name="Kind">Kind of payment (cash, card...).</param>
/// <param name="RequiresReference">Whether a payment reference must be captured.</param>
/// <param name="OpensDrawer">Whether paying with it opens the cash drawer.</param>
/// <param name="PluginProvider">Plugin that processes the payments of the method, when any.</param>
/// <param name="SortOrder">Position in the POS.</param>
/// <param name="BranchIds">Branches where the method is offered; null means every branch.</param>
[Audited(PermissionCodes.SettingsPaymentsManage)]
public sealed record CreatePaymentMethodCommand(
    [property: ClientGeneratedId] Guid? Id,
    string? Code,
    string? Name,
    PaymentKind Kind,
    bool RequiresReference,
    bool OpensDrawer,
    string? PluginProvider,
    int SortOrder,
    IReadOnlyList<Guid>? BranchIds) : ICommand<PaymentMethodDto>;

/// <summary>PATCH /payment-methods/{id}: changes a payment method; <c>ExpectedVersion</c> comes from <c>If-Match</c>.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="ExpectedVersion">Version the client saw (<c>If-Match</c>).</param>
/// <param name="Patch">Fields to change.</param>
[Audited(PermissionCodes.SettingsPaymentsManage)]
public sealed record UpdatePaymentMethodCommand(Guid Id, int ExpectedVersion, PaymentMethodPatch Patch) : ICommand<PaymentMethodDto>;

/// <summary>Deletes a method that no ledger line references; a used one can only be deactivated (INVALID_STATE).</summary>
[Audited(PermissionCodes.SettingsPaymentsManage)]
public sealed record DeletePaymentMethodCommand(Guid Id) : ICommand;

/// <summary>Input rules of <see cref="CreatePaymentMethodCommand"/>.</summary>
internal sealed class CreatePaymentMethodCommandValidator : AbstractValidator<CreatePaymentMethodCommand>
{
    /// <summary>Initializes the validation rules.</summary>
    public CreatePaymentMethodCommandValidator()
    {
        RuleFor(command => command.Code).NotEmpty().MaximumLength(40);
        RuleFor(command => command.Name).NotEmpty().MaximumLength(80);
        RuleFor(command => command.PluginProvider).MaximumLength(60);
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
        // FOR UPDATE: the writes that make history of the method hold it FOR SHARE until they commit (CashDbContext), so the history check below sees them.
        var method = await methods.LockMethodAsync(command.Id, cancellationToken);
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

        // The totals of a closing keep one row per method, and a late sync rewrites the cash row and the non-cash rows by method: a method that changed
        // kind would be both and overwrite itself. Its kind is fixed once it has history; another method takes the new kind.
        if (before.Kind != method.Kind && await methods.HasHistoryAsync(method.Id, cancellationToken))
        {
            unitOfWork.DiscardChanges();
            return Error.From(ErrorCodes.InvalidState, detail: "The method has recorded payments or closings: its kind cannot change; create another method instead");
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
