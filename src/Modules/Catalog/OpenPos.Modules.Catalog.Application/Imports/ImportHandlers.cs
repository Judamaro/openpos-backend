// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Imports;

/// <summary>An import job as the API returns it.</summary>
/// <param name="Id">The job.</param>
/// <param name="Type">The job type.</param>
/// <param name="Mode">The import mode.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="TotalRows">The rows read.</param>
/// <param name="ValidRows">The rows without errors.</param>
/// <param name="ErrorRows">The rows with errors.</param>
/// <param name="WarningRows">The rows with warnings.</param>
/// <param name="CreatedRows">The rows that created a product.</param>
/// <param name="UpdatedRows">The rows that updated a product.</param>
/// <param name="UnchangedRows">The rows that changed nothing.</param>
/// <param name="Options">The import options.</param>
/// <param name="FileAssetId">The asset holding the uploaded file.</param>
/// <param name="ErrorReportAssetId">The asset holding the error report, or null.</param>
/// <param name="FailureReason">Why the job failed, or null.</param>
/// <param name="CreatedBy">The user who uploaded the file, or null.</param>
/// <param name="CreatedAt">The upload instant.</param>
/// <param name="StartedAt">The instant the worker started, or null.</param>
/// <param name="FinishedAt">The instant the job finished, or null.</param>
/// <param name="Version">The version (ETag).</param>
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
    /// <summary>Maps a job.</summary>
    /// <param name="job">The job.</param>
    /// <returns>The DTO.</returns>
    public static ImportJobDto From(ImportJob job) => new(
        job.Id, job.Type, job.Mode, job.Status, job.TotalRows, job.ValidRows, job.ErrorRows, job.WarningRows, job.CreatedRows, job.UpdatedRows, job.UnchangedRows,
        job.Options, job.FileAssetId, job.ErrorReportAssetId, job.FailureReason, job.CreatedBy, job.CreatedAt, job.StartedAt, job.FinishedAt, job.Version);
}

/// <summary>Upload of the CSV: stores the file and queues the validation (run by the worker). Rejects oversize, non-UTF-8 and header-less files synchronously.</summary>
/// <param name="Content">The bytes of the file.</param>
/// <param name="Mode">The import mode.</param>
/// <param name="Options">The import options.</param>
public sealed record UploadProductImportCommand(byte[] Content, ImportMode Mode, ImportOptions Options) : ICommand<ImportJobDto>;

/// <summary>Gets an import job.</summary>
/// <param name="Id">The job.</param>
public sealed record GetImportJobQuery(Guid Id) : IQuery<ImportJobDto>;

/// <summary>Lists the rows of a validated job (CAT-03 RN-3), keyset-paged by row number.</summary>
/// <param name="Id">The job.</param>
/// <param name="Status">VALID, ERROR or WARNING, or null for all.</param>
/// <param name="Cursor">The cursor of the previous page, or null.</param>
/// <param name="Limit">The page size, or null for the default.</param>
public sealed record ListImportRowsQuery(Guid Id, string? Status, string? Cursor, int? Limit) : IQuery<CursorPage<ImportRowDto>>;

/// <summary>Queues the application of a validated job.</summary>
/// <param name="Id">The job.</param>
public sealed record ApplyImportJobCommand(Guid Id) : ICommand<ImportJobDto>;

/// <summary>Background: validates the uploaded file. Writes nothing but the job counters and the error report.</summary>
/// <param name="JobId">The job.</param>
public sealed record ValidateImportJobCommand(Guid JobId) : ICommand<ImportJobDto>;

/// <summary>Background: applies a validated job in batches of 1000 inside one transaction.</summary>
/// <param name="JobId">The job.</param>
public sealed record ApplyImportJobWorkCommand(Guid JobId) : ICommand<ImportJobDto>;

/// <summary>Limits of a product import (CAT-03 RN-7).</summary>
public static class ImportLimits
{
    /// <summary>The largest file accepted, in bytes.</summary>
    public const int MaxBytes = 20 * 1024 * 1024;

    /// <summary>The most data rows a file may have.</summary>
    public const int MaxRows = 50_000;

    /// <summary>The number of rows applied per batch.</summary>
    public const int BatchSize = 1000;
}

/// <summary>Handles the product import commands and queries (CAT-03).</summary>
/// <param name="jobs">The import job repository.</param>
/// <param name="products">The product repository.</param>
/// <param name="categories">The category repository.</param>
/// <param name="codec">The CSV codec.</param>
/// <param name="lookups">The import lookups.</param>
/// <param name="rowStore">The per-row validation results.</param>
/// <param name="assets">The asset store.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class ImportHandlers(
    IImportJobRepository jobs,
    IProductRepository products,
    ICategoryRepository categories,
    IProductCsvCodec codec,
    IProductImportLookups lookups,
    IImportRowStore rowStore,
    IAssetStore assets,
    ICatalogUnitOfWork unitOfWork,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<UploadProductImportCommand, ImportJobDto>,
    IQueryHandler<GetImportJobQuery, ImportJobDto>,
    IQueryHandler<ListImportRowsQuery, CursorPage<ImportRowDto>>,
    ICommandHandler<ApplyImportJobCommand, ImportJobDto>,
    ICommandHandler<ValidateImportJobCommand, ImportJobDto>,
    ICommandHandler<ApplyImportJobWorkCommand, ImportJobDto>
{
    /// <inheritdoc />
    public async Task<Result<ImportJobDto>> Handle(UploadProductImportCommand command, CancellationToken cancellationToken)
    {
        if (command.Content.Length > ImportLimits.MaxBytes)
        {
            return ImportErrors.FileTooLarge();
        }

        using var stream = new MemoryStream(command.Content, writable: false);
        var parsed = codec.Parse(stream, command.Options.Delimiter);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        if (parsed.Value.Rows.Count > ImportLimits.MaxRows)
        {
            return ImportErrors.TooManyRows(ImportLimits.MaxRows);
        }

        var asset = await assets.SaveAsync(command.Content, "text/csv", cancellationToken);
        var job = ImportJob.Upload(command.Mode, command.Options, asset.Id);
        jobs.Add(job);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("catalog.import.uploaded", "import_job", job.Id.ToString(), After: new { mode = command.Mode, rows = parsed.Value.Rows.Count }), cancellationToken);
        return ImportJobDto.From(job);
    }

    /// <inheritdoc />
    public async Task<Result<ImportJobDto>> Handle(GetImportJobQuery query, CancellationToken cancellationToken) =>
        await jobs.GetAsync(query.Id, cancellationToken) is { } job ? ImportJobDto.From(job) : ImportErrors.JobNotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<ImportRowDto>>> Handle(ListImportRowsQuery query, CancellationToken cancellationToken)
    {
        string? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            status = query.Status.Trim().ToUpperInvariant();
            if (!ImportRowStatuses.All.Contains(status))
            {
                return Error.Validation("status", "must be VALID, ERROR or WARNING");
            }
        }

        int? afterRow = null;
        if (query.Cursor is not null)
        {
            if (!CursorCodec.TryDecode<ImportRowCursor>(query.Cursor, out var cursor))
            {
                return Error.Validation("cursor", "is not valid", "invalid_cursor");
            }

            afterRow = cursor.Row;
        }

        if (await jobs.GetAsync(query.Id, cancellationToken) is null)
        {
            return ImportErrors.JobNotFound();
        }

        var limit = PageLimits.Normalize(query.Limit);
        var page = await rowStore.ListAsync(query.Id, status, afterRow, limit + 1, cancellationToken);
        var data = page.Take(limit).ToList();
        var next = page.Count > limit ? CursorCodec.Encode(new ImportRowCursor(data[^1].Row)) : null;
        return new CursorPage<ImportRowDto>(data, next);
    }

    /// <inheritdoc />
    public async Task<Result<ImportJobDto>> Handle(ApplyImportJobCommand command, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(command.Id, cancellationToken);
        if (job is null)
        {
            return ImportErrors.JobNotFound();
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

    /// <inheritdoc />
    public async Task<Result<ImportJobDto>> Handle(ValidateImportJobCommand command, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(command.JobId, cancellationToken);
        if (job is null)
        {
            return ImportErrors.JobNotFound();
        }

        var planned = await PlanAsync(job, cancellationToken);
        if (planned.IsFailure)
        {
            await rowStore.DeleteAsync(job.Id, cancellationToken);
            job.Fail(planned.Error.Detail ?? planned.Error.Message, null, null, clock.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ImportJobDto.From(job);
        }

        var report = await StoreReport(planned.Value.Issues, cancellationToken);
        await rowStore.ReplaceAsync(job.Id, ImportRowRecords.From(planned.Value), cancellationToken);
        job.CompleteValidation(planned.Value.Counts, report);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ImportJobDto.From(job);
    }

    /// <inheritdoc />
    public async Task<Result<ImportJobDto>> Handle(ApplyImportJobWorkCommand command, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(command.JobId, cancellationToken);
        if (job is null)
        {
            return ImportErrors.JobNotFound();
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
        await rowStore.DeleteAsync(job.Id, cancellationToken);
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
            return ImportErrors.FileUnavailable();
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

        var work = plan.Rows.Where(row => row.Action is RowAction.Create or RowAction.Update).ToList();
        foreach (var batch in work.Chunk(ImportLimits.BatchSize))
        {
            var updates = batch.Where(row => row.Action == RowAction.Update).Select(row => row.Existing!.VariantId).ToList();
            var tracked = (await products.GetByVariantIdsAsync(updates, cancellationToken)).ToDictionary(pair => pair.Variant.Id);
            var pending = new List<IIntegrationEvent>();

            foreach (var row in batch)
            {
                var values = row.Values;
                if (row.Action == RowAction.Create)
                {
                    var product = Product.Create(new ProductDraft(
                        null, values.CategoryId, values.Name!, null, null, values.TaxProfileId, values.TrackStock ?? true, values.SellBy ?? SellBy.Unit, values.Uom, false, false, false, null)).Value;
                    var variant = ProductVariant.CreateDefault(product.Id, row.Sku, values.Price!.Value, values.Cost ?? 0m, product.AllowZeroPrice, values.LowStockThreshold).Value;
                    variant.SetBarcodes(values.Barcodes);
                    if (values.Status == ItemStatus.Archived)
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
                    values.Name,
                    CategoryId: values.CategoryId is null ? default : Patchable<Guid?>.Of(values.CategoryId),
                    TaxProfileId: values.TaxProfileId is null ? default : Patchable<Guid?>.Of(values.TaxProfileId),
                    TrackStock: values.TrackStock,
                    SellBy: values.SellBy,
                    Uom: values.Uom);
                changed.AddRange(existingProduct.Update(patch).Value);

                if (values.LowStockThreshold is not null)
                {
                    changed.AddRange(existingVariant.Update(new VariantPatch(LowStockThreshold: Patchable<decimal?>.Of(values.LowStockThreshold))).Value);
                }

                if (values.Price is not null || values.Cost is not null)
                {
                    var entry = existingVariant.ChangePrice(values.Price ?? existingVariant.Price, values.Cost, existingProduct.AllowZeroPrice, source, job.CreatedBy, clock.UtcNow).Value;
                    if (entry is not null)
                    {
                        products.AddPriceHistory(entry);
                        changed.Add("price");
                        pending.Add(new PriceChanged(existingVariant.Id, existingProduct.Id, existingVariant.Sku, entry.OldPrice, entry.NewPrice, entry.OldCost, entry.NewCost, source));
                    }
                }

                var before = existingVariant.Barcodes.Count;
                foreach (var barcode in values.Barcodes)
                {
                    existingVariant.AddBarcode(barcode);
                }

                if (existingVariant.Barcodes.Count != before)
                {
                    changed.Add("barcodes");
                }

                if (values.Status == ItemStatus.Archived && existingProduct.Status == ItemStatus.Active)
                {
                    existingProduct.Archive();
                    existingVariant.Archive();
                    changed.Add("status");
                }
                else if (values.Status == ItemStatus.Active && existingProduct.Status == ItemStatus.Archived)
                {
                    existingProduct.Restore();
                    existingVariant.Restore();
                    changed.Add("status");
                }

                unitOfWork.Touch(existingProduct);
                pending.Add(new ProductUpdated(existingProduct.Id, existingVariant.Id, changed, source));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            foreach (var integrationEvent in pending)
            {
                await PublishAsync(integrationEvent, cancellationToken);
            }

            unitOfWork.ClearTracking();
        }
    }

    private Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken) => integrationEvent switch
    {
        ProductCreated created => events.PublishAsync(created, cancellationToken: cancellationToken),
        ProductUpdated updated => events.PublishAsync(updated, cancellationToken: cancellationToken),
        PriceChanged changed => events.PublishAsync(changed, cancellationToken: cancellationToken),
        _ => Task.CompletedTask,
    };
}
