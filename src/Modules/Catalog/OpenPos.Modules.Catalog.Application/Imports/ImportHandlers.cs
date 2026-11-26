// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Contracts.Events;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.Modules.Platform.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Events;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Application.Imports;

public sealed record ImportJobDto(
    Guid Id,
    string Type,
    ImportMode Mode,
    ImportJobStatus Status,
    int TotalRows,
    int ValidRows,
    int ErrorRows,
    int WarningRows,
    int CreatedRows,
    int UpdatedRows,
    int UnchangedRows,
    ImportOptions Options,
    Guid FileAssetId,
    Guid? ErrorReportAssetId,
    string? FailureReason,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    int Version) : IVersioned
{
    public static ImportJobDto From(ImportJob j) => new(
        j.Id, j.Type, j.Mode, j.Status, j.TotalRows, j.ValidRows, j.ErrorRows, j.WarningRows, j.CreatedRows, j.UpdatedRows, j.UnchangedRows,
        j.Options, j.FileAssetId, j.ErrorReportAssetId, j.FailureReason, j.CreatedBy, j.CreatedAt, j.StartedAt, j.FinishedAt, j.Version);
}

/// <summary>Upload of the CSV: stores the file and queues the validation (run by the worker). Rejects oversize, non-UTF-8 and header-less files synchronously.</summary>
public sealed record UploadProductImportCommand(byte[] Content, ImportMode Mode, ImportOptions Options) : ICommand<ImportJobDto>;

public sealed record GetImportJobQuery(Guid Id) : IQuery<ImportJobDto>;

public sealed record ApplyImportJobCommand(Guid Id) : ICommand<ImportJobDto>;

/// <summary>Background: validates the uploaded file. Writes nothing but the job counters and the error report.</summary>
public sealed record ValidateImportJobCommand(Guid JobId) : ICommand<ImportJobDto>;

/// <summary>Background: applies a validated job in batches of 1000 inside one transaction.</summary>
public sealed record ApplyImportJobWorkCommand(Guid JobId) : ICommand<ImportJobDto>;

/// <summary>Limits of a product import (CAT-03 RN-7).</summary>
public static class ImportLimits
{
    public const int MaxBytes = 20 * 1024 * 1024;
    public const int MaxRows = 50_000;
    public const int BatchSize = 1000;
}

internal sealed class ImportHandlers(
    IImportJobRepository jobs,
    IProductRepository products,
    ICategoryRepository categories,
    IProductCsvCodec codec,
    IProductImportLookups lookups,
    IAssetStore assets,
    ICatalogUnitOfWork unitOfWork,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<UploadProductImportCommand, ImportJobDto>,
    IQueryHandler<GetImportJobQuery, ImportJobDto>,
    ICommandHandler<ApplyImportJobCommand, ImportJobDto>,
    ICommandHandler<ValidateImportJobCommand, ImportJobDto>,
    ICommandHandler<ApplyImportJobWorkCommand, ImportJobDto>
{
    public async Task<Result<ImportJobDto>> Handle(UploadProductImportCommand command, CancellationToken cancellationToken)
    {
        if (command.Content.Length > ImportLimits.MaxBytes)
        {
            return Error.From(ErrorCodes.FileTooLarge, detail: "The file must not exceed 20 MB");
        }

        using var stream = new MemoryStream(command.Content, writable: false);
        var parsed = codec.Parse(stream, command.Options.Delimiter);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        if (parsed.Value.Rows.Count > ImportLimits.MaxRows)
        {
            return Error.From(ErrorCodes.FileTooLarge, detail: $"The file must not exceed {ImportLimits.MaxRows} rows");
        }

        var asset = await assets.SaveAsync(command.Content, "text/csv", cancellationToken);
        var job = ImportJob.Upload(command.Mode, command.Options, asset.Id);
        jobs.Add(job);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("catalog.import.uploaded", "import_job", job.Id.ToString(), After: new { mode = command.Mode, rows = parsed.Value.Rows.Count }), cancellationToken);
        return ImportJobDto.From(job);
    }

    public async Task<Result<ImportJobDto>> Handle(GetImportJobQuery query, CancellationToken cancellationToken) =>
        await jobs.GetAsync(query.Id, cancellationToken) is { } job ? ImportJobDto.From(job) : Error.NotFound("Import job not found");

    public async Task<Result<ImportJobDto>> Handle(ApplyImportJobCommand command, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(command.Id, cancellationToken);
        if (job is null)
        {
            return Error.NotFound("Import job not found");
        }

        var queued = job.RequestApply();
        if (queued.IsFailure)
        {
            return queued.Error;
        }

        unitOfWork.SetExpectedVersion(job, job.Version);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("catalog.import.apply_requested", "import_job", job.Id.ToString()), cancellationToken);
        return ImportJobDto.From(job);
    }

    public async Task<Result<ImportJobDto>> Handle(ValidateImportJobCommand command, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(command.JobId, cancellationToken);
        if (job is null)
        {
            return Error.NotFound("Import job not found");
        }

        var planned = await PlanAsync(job, cancellationToken);
        if (planned.IsFailure)
        {
            job.Fail(planned.Error.Detail ?? planned.Error.Message, null, null, clock.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ImportJobDto.From(job);
        }

        var report = await StoreReport(planned.Value.Issues, cancellationToken);
        job.CompleteValidation(planned.Value.Counts, report);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ImportJobDto.From(job);
    }

    public async Task<Result<ImportJobDto>> Handle(ApplyImportJobWorkCommand command, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(command.JobId, cancellationToken);
        if (job is null)
        {
            return Error.NotFound("Import job not found");
        }

        var planned = await PlanAsync(job, cancellationToken);
        if (planned.IsFailure)
        {
            job.Fail(planned.Error.Detail ?? planned.Error.Message, null, null, clock.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ImportJobDto.From(job);
        }

        var plan = planned.Value;
        var report = await StoreReport(plan.Issues, cancellationToken);
        if (plan.Counts.ErrorRows > 0 && !job.Options.SkipInvalid)
        {
            job.Fail($"{plan.Counts.ErrorRows} row(s) are invalid and skip_invalid is false; nothing was applied", plan.Counts with { CreatedRows = 0, UpdatedRows = 0 }, report, clock.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ImportJobDto.From(job);
        }

        await ApplyPlanAsync(job, plan, cancellationToken);
        job.CompleteApplication(plan.Counts, report, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("catalog.import.applied", "import_job", job.Id.ToString(), After: new { plan.Counts.CreatedRows, plan.Counts.UpdatedRows, plan.Counts.UnchangedRows, plan.Counts.ErrorRows }),
            cancellationToken);
        await events.PublishAsync(
            new ImportCompleted(job.Id, job.Type, job.Mode.ToString().ToUpperInvariant(), plan.Counts.TotalRows, plan.Counts.CreatedRows, plan.Counts.UpdatedRows, plan.Counts.UnchangedRows, plan.Counts.ErrorRows),
            cancellationToken: cancellationToken);
        return ImportJobDto.From(job);
    }

    private async Task<Result<ImportPlan>> PlanAsync(ImportJob job, CancellationToken cancellationToken)
    {
        await using var file = await assets.OpenAsync(job.FileAssetId, cancellationToken);
        if (file is null)
        {
            return Error.NotFound("The uploaded file is no longer available");
        }

        var document = codec.Parse(file.Content, job.Options.Delimiter);
        if (document.IsFailure)
        {
            return document.Error;
        }

        return await new ProductImportPlanner(lookups).PlanAsync(document.Value, job.Mode, job.Options, cancellationToken);
    }

    private async Task<Guid?> StoreReport(IReadOnlyList<CsvIssue> issues, CancellationToken cancellationToken)
    {
        if (issues.Count == 0)
        {
            return null;
        }

        return (await assets.SaveAsync(codec.WriteIssues(issues), "text/csv", cancellationToken)).Id;
    }

    private async Task ApplyPlanAsync(ImportJob job, ImportPlan plan, CancellationToken cancellationToken)
    {
        var source = $"import:{job.Id}";
        foreach (var planned in plan.CategoriesToCreate)
        {
            var category = Category.Create(planned.Name, planned.ParentId, null, null, 0, null, planned.Id);
            categories.Add(category.Value);
        }


        var work = plan.Rows.Where(r => r.Action is RowAction.Create or RowAction.Update).ToList();
        foreach (var batch in work.Chunk(ImportLimits.BatchSize))
        {
            var updates = batch.Where(r => r.Action == RowAction.Update).Select(r => r.Existing!.VariantId).ToList();
            var tracked = (await products.GetByVariantIdsAsync(updates, cancellationToken)).ToDictionary(t => t.Variant.Id);
            var pending = new List<IIntegrationEvent>();

            foreach (var row in batch)
            {
                var v = row.Values;
                if (row.Action == RowAction.Create)
                {
                    var product = Product.Create(new ProductDraft(
                        null, v.CategoryId, v.Name!, null, null, v.TaxProfileId, v.TrackStock ?? true, v.SellBy ?? SellBy.Unit, v.Uom, false, false, false, null)).Value;
                    var variant = ProductVariant.CreateDefault(product.Id, row.Sku, v.Price!.Value, v.Cost ?? 0m, product.AllowZeroPrice, v.LowStockThreshold).Value;
                    variant.SetBarcodes(v.Barcodes);
                    if (v.Status == ItemStatus.Archived)
                    {
                        product.Archive();
                        variant.Archive();
                    }

                    products.Add(product, variant);
                    pending.Add(new ProductCreated(product.Id, variant.Id, variant.Sku, product.Name, product.CategoryId, source));
                    continue;
                }

                var (existingProduct, existingVariant) = tracked[row.Existing!.VariantId];
                var changed = new List<string>();
                var patch = new ProductPatch(
                    v.Name,
                    CategoryId: v.CategoryId is null ? default : Patchable<Guid?>.Of(v.CategoryId),
                    TaxProfileId: v.TaxProfileId is null ? default : Patchable<Guid?>.Of(v.TaxProfileId),
                    TrackStock: v.TrackStock,
                    SellBy: v.SellBy,
                    Uom: v.Uom);
                changed.AddRange(existingProduct.Update(patch).Value);

                if (v.LowStockThreshold is not null)
                {
                    changed.AddRange(existingVariant.Update(new VariantPatch(LowStockThreshold: Patchable<decimal?>.Of(v.LowStockThreshold))).Value);
                }

                if (v.Price is not null || v.Cost is not null)
                {
                    var entry = existingVariant.ChangePrice(v.Price ?? existingVariant.Price, v.Cost, existingProduct.AllowZeroPrice, source, job.CreatedBy, clock.UtcNow).Value;
                    if (entry is not null)
                    {
                        products.AddPriceHistory(entry);
                        changed.Add("price");
                        pending.Add(new PriceChanged(existingVariant.Id, existingProduct.Id, existingVariant.Sku, entry.OldPrice, entry.NewPrice, entry.OldCost, entry.NewCost, source));
                    }
                }

                var before = existingVariant.Barcodes.Count;
                foreach (var barcode in v.Barcodes)
                {
                    existingVariant.AddBarcode(barcode);
                }

                if (existingVariant.Barcodes.Count != before)
                {
                    changed.Add("barcodes");
                }

                if (v.Status == ItemStatus.Archived && existingProduct.Status == ItemStatus.Active)
                {
                    existingProduct.Archive();
                    existingVariant.Archive();
                    changed.Add("status");
                }
                else if (v.Status == ItemStatus.Active && existingProduct.Status == ItemStatus.Archived)
                {
                    existingProduct.Restore();
                    existingVariant.Restore();
                    changed.Add("status");
                }

                unitOfWork.Touch(existingProduct);
                pending.Add(new ProductUpdated(existingProduct.Id, existingVariant.Id, changed, source));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            foreach (var evt in pending)
            {
                await PublishAsync(evt, cancellationToken);
            }

            unitOfWork.ClearTracking();
        }
    }

    private Task PublishAsync(IIntegrationEvent evt, CancellationToken cancellationToken) => evt switch
    {
        ProductCreated e => events.PublishAsync(e, cancellationToken: cancellationToken),
        ProductUpdated e => events.PublishAsync(e, cancellationToken: cancellationToken),
        PriceChanged e => events.PublishAsync(e, cancellationToken: cancellationToken),
        _ => Task.CompletedTask,
    };
}
