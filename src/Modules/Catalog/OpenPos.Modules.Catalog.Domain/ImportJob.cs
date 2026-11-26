// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Catalog.Domain;

public enum ImportMode
{
    CreateOnly,
    UpdateOnly,
    Upsert,
}

public enum ImportJobStatus
{
    Uploaded,
    Validating,
    Validated,
    Applying,
    Completed,
    Failed,
}

/// <summary>Options of a product import (stored as JSON on the job).</summary>
public sealed record ImportOptions(char Delimiter, bool SkipInvalid, bool CreateMissingCategories);

/// <summary>Counters of a validation or application pass.</summary>
public sealed record ImportCounts(int TotalRows, int ValidRows, int ErrorRows, int WarningRows, int CreatedRows, int UpdatedRows, int UnchangedRows);

/// <summary>
/// A CSV import in two phases (CAT-03): upload (UPLOADED), validation by the worker (VALIDATING, VALIDATED) and application
/// (APPLYING, COMPLETED). Applying is allowed only once, from VALIDATED.
/// </summary>
public sealed class ImportJob : AggregateRoot<Guid>
{
    public const string ProductsType = "PRODUCTS";

    private ImportJob()
    {
    }

    public string Type { get; private set; } = ProductsType;

    public ImportMode Mode { get; private set; }

    public ImportJobStatus Status { get; private set; } = ImportJobStatus.Uploaded;

    public int TotalRows { get; private set; }

    public int ValidRows { get; private set; }

    public int ErrorRows { get; private set; }

    public int WarningRows { get; private set; }

    public int CreatedRows { get; private set; }

    public int UpdatedRows { get; private set; }

    public int UnchangedRows { get; private set; }

    public Guid FileAssetId { get; private set; }

    public Guid? ErrorReportAssetId { get; private set; }

    public ImportOptions Options { get; private set; } = new(',', false, false);

    public string? FailureReason { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public static ImportJob Upload(ImportMode mode, ImportOptions options, Guid fileAssetId) =>
        new() { Id = Guid.CreateVersion7(), Mode = mode, Options = options, FileAssetId = fileAssetId };

    public void BeginValidation(DateTimeOffset now)
    {
        Status = ImportJobStatus.Validating;
        StartedAt ??= now;
    }

    public void CompleteValidation(ImportCounts counts, Guid? errorReportAssetId)
    {
        Status = ImportJobStatus.Validated;
        Count(counts);
        ErrorReportAssetId = errorReportAssetId;
    }

    /// <summary>Queues the application. Only a VALIDATED job can be applied; a job that was applied (or is being applied) is JOB_ALREADY_APPLIED.</summary>
    public Result RequestApply()
    {
        switch (Status)
        {
            case ImportJobStatus.Validated:
                Status = ImportJobStatus.Applying;
                return Result.Success();
            case ImportJobStatus.Applying or ImportJobStatus.Completed:
                return Error.From(ErrorCodes.JobAlreadyApplied);
            default:
                return Error.From(ErrorCodes.JobNotValidated, detail: $"The job is {Status.ToString().ToUpperInvariant()}");
        }
    }

    public void CompleteApplication(ImportCounts counts, Guid? errorReportAssetId, DateTimeOffset now)
    {
        Status = ImportJobStatus.Completed;
        Count(counts);
        ErrorReportAssetId = errorReportAssetId ?? ErrorReportAssetId;
        FinishedAt = now;
    }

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
