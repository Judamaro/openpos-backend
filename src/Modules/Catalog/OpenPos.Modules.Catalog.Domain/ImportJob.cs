// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>
/// A CSV import in two phases (CAT-03): upload (UPLOADED), validation by the worker (VALIDATING, VALIDATED) and application
/// (APPLYING, COMPLETED). Applying is allowed only once, from VALIDATED.
/// </summary>
public sealed class ImportJob : AggregateRoot<Guid>
{
    /// <summary>The job type of product imports.</summary>
    public const string ProductsType = "PRODUCTS";

    /// <summary>Required by Entity Framework Core.</summary>
    private ImportJob()
    {
    }

    /// <summary>Gets the job type.</summary>
    public string Type { get; private set; } = ProductsType;

    /// <summary>Gets the import mode.</summary>
    public ImportMode Mode { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public ImportJobStatus Status { get; private set; } = ImportJobStatus.Uploaded;

    /// <summary>Gets the rows read.</summary>
    public int TotalRows { get; private set; }

    /// <summary>Gets the rows without errors.</summary>
    public int ValidRows { get; private set; }

    /// <summary>Gets the rows with errors.</summary>
    public int ErrorRows { get; private set; }

    /// <summary>Gets the rows with warnings.</summary>
    public int WarningRows { get; private set; }

    /// <summary>Gets the rows that created a product.</summary>
    public int CreatedRows { get; private set; }

    /// <summary>Gets the rows that updated a product.</summary>
    public int UpdatedRows { get; private set; }

    /// <summary>Gets the rows that changed nothing.</summary>
    public int UnchangedRows { get; private set; }

    /// <summary>Gets the asset holding the uploaded file.</summary>
    public Guid FileAssetId { get; private set; }

    /// <summary>Gets the asset holding the error report, or null when there is none.</summary>
    public Guid? ErrorReportAssetId { get; private set; }

    /// <summary>Gets the import options.</summary>
    public ImportOptions Options { get; private set; } = new(',', false, false);

    /// <summary>Gets why the job failed, or null.</summary>
    public string? FailureReason { get; private set; }

    /// <summary>Gets the instant the worker started, or null.</summary>
    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>Gets the instant the job finished, or null.</summary>
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>Creates a job for an uploaded file.</summary>
    /// <param name="mode">The import mode.</param>
    /// <param name="options">The import options.</param>
    /// <param name="fileAssetId">The asset holding the uploaded file.</param>
    /// <returns>The job in UPLOADED status.</returns>
    public static ImportJob Upload(ImportMode mode, ImportOptions options, Guid fileAssetId) =>
        new() { Id = Guid.CreateVersion7(), Mode = mode, Options = options, FileAssetId = fileAssetId };

    /// <summary>Marks the start of the validation.</summary>
    /// <param name="now">The current instant.</param>
    public void BeginValidation(DateTimeOffset now)
    {
        Status = ImportJobStatus.Validating;
        StartedAt ??= now;
    }

    /// <summary>Marks the end of the validation.</summary>
    /// <param name="counts">The counters of the pass.</param>
    /// <param name="errorReportAssetId">The error report asset, or null when there are no errors.</param>
    public void CompleteValidation(ImportCounts counts, Guid? errorReportAssetId)
    {
        Status = ImportJobStatus.Validated;
        Count(counts);
        ErrorReportAssetId = errorReportAssetId;
    }

    /// <summary>Queues the application. Only a VALIDATED job can be applied; a job that was applied (or is being applied) is JOB_ALREADY_APPLIED.</summary>
    /// <returns>Success, or JOB_ALREADY_APPLIED / JOB_NOT_VALIDATED.</returns>
    public Result RequestApply()
    {
        switch (Status)
        {
            case ImportJobStatus.Validated:
                Status = ImportJobStatus.Applying;
                return Result.Success();
            case ImportJobStatus.Applying or ImportJobStatus.Completed:
                return ImportErrors.AlreadyApplied();
            default:
                return ImportErrors.NotValidated(Status);
        }
    }

    /// <summary>Marks the end of the application.</summary>
    /// <param name="counts">The counters of the pass.</param>
    /// <param name="errorReportAssetId">The error report asset, or null to keep the current one.</param>
    /// <param name="now">The current instant.</param>
    public void CompleteApplication(ImportCounts counts, Guid? errorReportAssetId, DateTimeOffset now)
    {
        Status = ImportJobStatus.Completed;
        Count(counts);
        ErrorReportAssetId = errorReportAssetId ?? ErrorReportAssetId;
        FinishedAt = now;
    }

    /// <summary>Marks the job as failed.</summary>
    /// <param name="reason">Why the job failed; truncated to 500 characters.</param>
    /// <param name="counts">The counters reached so far, if any.</param>
    /// <param name="errorReportAssetId">The error report asset, or null to keep the current one.</param>
    /// <param name="now">The current instant.</param>
    public void Fail(string reason, ImportCounts? counts, Guid? errorReportAssetId, DateTimeOffset now)
    {
        Status = ImportJobStatus.Failed;
        FailureReason = reason.Length > 500 ? reason[..500] : reason;
        if (counts is not null)
        {
            Count(counts);
        }

        ErrorReportAssetId = errorReportAssetId ?? ErrorReportAssetId;
        FinishedAt = now;
    }

    private void Count(ImportCounts counts)
    {
        TotalRows = counts.TotalRows;
        ValidRows = counts.ValidRows;
        ErrorRows = counts.ErrorRows;
        WarningRows = counts.WarningRows;
        CreatedRows = counts.CreatedRows;
        UpdatedRows = counts.UpdatedRows;
        UnchangedRows = counts.UnchangedRows;
    }
}
