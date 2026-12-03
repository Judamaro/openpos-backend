// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Suppliers;

/// <summary>Handlers of the supplier requests (COM-01): list, read, create, update (including activation) and delete.</summary>
/// <param name="suppliers">Supplier repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="unitOfWork">Unit of work of the module.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class SupplierHandlers(ISupplierRepository suppliers, ISupplierQueries queries, IPurchasingUnitOfWork unitOfWork, IEventBus events) :
    IQueryHandler<GetSupplierQuery, SupplierDto>,
    IQueryHandler<ListSuppliersQuery, CursorPage<SupplierDto>>,
    ICommandHandler<CreateSupplierCommand, SupplierDto>,
    ICommandHandler<UpdateSupplierCommand, SupplierDto>,
    ICommandHandler<DeleteSupplierCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<SupplierDto>> Handle(GetSupplierQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, cancellationToken) is { } dto ? dto : SupplierErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<SupplierDto>>> Handle(ListSuppliersQuery query, CancellationToken cancellationToken)
    {
        string? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            status = query.Status.Trim().ToUpperInvariant();
            if (status is not ("ACTIVE" or "INACTIVE"))
            {
                return SupplierErrors.StatusInvalid();
            }
        }

        var text = string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim();
        return await queries.ListAsync(text, status, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<SupplierDto>> Handle(CreateSupplierCommand command, CancellationToken cancellationToken)
    {
        var created = Supplier.Create(Guid.CreateVersion7(), command.Name, command.TaxId, command.Code, command.Email, command.Phone, command.PaymentTermsDays ?? 0, command.Notes);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var supplier = created.Value;
        var duplicate = await suppliers.FindDuplicateFieldAsync(supplier.TaxIdNormalized, supplier.Code, null, cancellationToken);
        if (duplicate is not null)
        {
            return SupplierErrors.Duplicate(duplicate);
        }

        suppliers.Add(supplier);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new SupplierCreated(supplier.Id, supplier.Name, supplier.Code), cancellationToken: cancellationToken);
        return (await queries.GetAsync(supplier.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<SupplierDto>> Handle(UpdateSupplierCommand command, CancellationToken cancellationToken)
    {
        var supplier = await suppliers.GetForUpdateAsync(command.Id, cancellationToken);
        if (supplier is null)
        {
            return SupplierErrors.NotFound();
        }

        var version = supplier.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var updated = supplier.Update(command.Patch, out var changed);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        if (changed.Count == 0)
        {
            return (await queries.GetAsync(supplier.Id, cancellationToken))!;
        }

        var duplicate = await suppliers.FindDuplicateFieldAsync(supplier.TaxIdNormalized, supplier.Code, supplier.Id, cancellationToken);
        if (duplicate is not null)
        {
            unitOfWork.DiscardChanges();
            return SupplierErrors.Duplicate(duplicate);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new SupplierUpdated(supplier.Id, changed), cancellationToken: cancellationToken);
        return (await queries.GetAsync(supplier.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> Handle(DeleteSupplierCommand command, CancellationToken cancellationToken)
    {
        var supplier = await suppliers.GetForUpdateAsync(command.Id, cancellationToken);
        if (supplier is null)
        {
            return SupplierErrors.NotFound();
        }

        if (await suppliers.HasDocumentsAsync(supplier.Id, cancellationToken))
        {
            return SupplierErrors.InUse();
        }

        suppliers.Remove(supplier);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
