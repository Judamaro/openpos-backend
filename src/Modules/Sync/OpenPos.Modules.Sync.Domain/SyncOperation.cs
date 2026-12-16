// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>A terminal operation the server processed, with its result: the idempotency record of <c>POST /sync/push</c> (OFF-02 RN-2).</summary>
public sealed class SyncOperation : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private SyncOperation()
    {
    }

    /// <summary>Gets the operation id the terminal generated (UUID v7); it is the key.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the terminal that sent it.</summary>
    public Guid TerminalId { get; private set; }

    /// <summary>Gets the kind of operation, e.g. <c>sale.completed_offline</c>.</summary>
    public string Type { get; private set; } = string.Empty;

    /// <summary>Gets the document the operation created or resolved to, if any.</summary>
    public Guid? DocumentId { get; private set; }

    /// <summary>Gets the status of the result: one of <see cref="SyncOperationStatus"/>.</summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary>Gets the result returned to the terminal, as JSON.</summary>
    public string Result { get; private set; } = "{}";

    /// <summary>
    /// Gets whether this server recorded the operation knowing that Sales wrote its sale with <c>sync_applied</c> set (same transaction). Rows an older
    /// writer inserted stay false, which is what the repair of <c>sync_applied</c> looks for.
    /// </summary>
    public bool SaleFlagged { get; private set; }

    /// <summary>Gets when the terminal created the operation.</summary>
    public DateTimeOffset ClientCreatedAt { get; private set; }

    /// <summary>Gets when the server processed it.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    /// <summary>Records the result of an operation.</summary>
    /// <param name="id">The operation id.</param>
    /// <param name="terminalId">The terminal.</param>
    /// <param name="type">The kind of operation.</param>
    /// <param name="documentId">The document, if any.</param>
    /// <param name="status">The status of the result.</param>
    /// <param name="result">The result as JSON.</param>
    /// <param name="clientCreatedAt">When the terminal created it.</param>
    /// <param name="receivedAt">When the server processed it.</param>
    /// <param name="saleFlagged">True when the sale it applied was written with <c>sync_applied</c> in the same transaction.</param>
    /// <returns>The record.</returns>
    public static SyncOperation Record(Guid id, Guid terminalId, string type, Guid? documentId, string status, string result, DateTimeOffset clientCreatedAt, DateTimeOffset receivedAt, bool saleFlagged = false) =>
        new()
        {
            Id = id,
            TerminalId = terminalId,
            Type = type,
            DocumentId = documentId,
            Status = status,
            Result = result,
            ClientCreatedAt = clientCreatedAt,
            ReceivedAt = receivedAt,
            SaleFlagged = saleFlagged,
        };
}

/// <summary>The statuses of the result of an operation (OFF-02 RN-4).</summary>
public static class SyncOperationStatus
{
    /// <summary>Applied without conflicts.</summary>
    public const string Applied = "APPLIED";

    /// <summary>Already processed: the original result is returned.</summary>
    public const string Duplicate = "DUPLICATE";

    /// <summary>Applied, with a conflict open in the inbox.</summary>
    public const string Conflict = "CONFLICT";

    /// <summary>Not applicable; it is not retried.</summary>
    public const string Rejected = "REJECTED";
}

/// <summary>The operation types a terminal can queue (OFF-02 RN-5).</summary>
public static class SyncOperationTypes
{
    /// <summary>A customer created offline.</summary>
    public const string CustomerCreated = "customer.created_offline";

    /// <summary>A cash movement recorded offline.</summary>
    public const string CashMovement = "cash.movement_offline";

    /// <summary>A sale completed offline, with its payments.</summary>
    public const string SaleCompleted = "sale.completed_offline";

    /// <summary>Tells whether a type is one the server knows.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True for the three known types.</returns>
    public static bool IsKnown(string? type) => type is CustomerCreated or CashMovement or SaleCompleted;
}
