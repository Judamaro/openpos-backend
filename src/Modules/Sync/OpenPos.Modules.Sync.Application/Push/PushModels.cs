// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Push;

/// <summary>One operation of a push batch.</summary>
/// <param name="OpId">The id the terminal generated (UUID v7).</param>
/// <param name="Type">The kind of operation.</param>
/// <param name="ClientCreatedAt">When the terminal created it.</param>
/// <param name="Payload">The document, as the terminal sent it.</param>
public sealed record PushOperation(Guid? OpId, string? Type, DateTimeOffset? ClientCreatedAt, JsonElement? Payload);

/// <summary>Body of <c>POST /sync/push</c>.</summary>
/// <param name="TerminalId">The terminal that sends the batch.</param>
/// <param name="Operations">The operations, from 1 to 100.</param>
public sealed record PushRequest(Guid? TerminalId, IReadOnlyList<PushOperation>? Operations);

/// <summary>The error of a rejected operation.</summary>
/// <param name="Code">The error code, e.g. <c>SALE_INVALID</c>.</param>
/// <param name="Detail">What is wrong.</param>
public sealed record OperationError(string Code, string? Detail);

/// <summary>The result of one operation.</summary>
/// <param name="OpId">The operation id.</param>
/// <param name="Status">APPLIED, DUPLICATE, CONFLICT or REJECTED.</param>
/// <param name="DocumentId">The document the operation created or resolved to.</param>
/// <param name="ServerTicketNumber">The ticket number the register gave a sale.</param>
/// <param name="ConflictId">The conflict opened, if any.</param>
/// <param name="Error">Why it was rejected.</param>
public sealed record OperationResult(Guid OpId, string Status, Guid? DocumentId, string? ServerTicketNumber, Guid? ConflictId, OperationError? Error);

/// <summary>Response of <c>POST /sync/push</c>: one result per operation, in the order sent.</summary>
/// <param name="Results">The results.</param>
public sealed record PushResponse(IReadOnlyList<OperationResult> Results);

/// <summary>Pushes the queue of a terminal (OFF-02).</summary>
/// <param name="DeviceToken">The device token of the terminal.</param>
/// <param name="Request">The body.</param>
public sealed record PushCommand(string? DeviceToken, PushRequest Request) : ICommand<PushResponse>, INonTransactionalCommand;

/// <summary>The terminal and the instant a batch is processed with.</summary>
/// <param name="Terminal">The terminal of the device token.</param>
/// <param name="Now">The server instant.</param>
internal sealed record BatchContext(TerminalInfo Terminal, DateTimeOffset Now);

/// <summary>How the execution of one operation ended.</summary>
internal enum ExecutionKind
{
    /// <summary>Applied and committed in its own transaction.</summary>
    Applied,

    /// <summary>Already processed: nothing changed.</summary>
    Duplicate,

    /// <summary>Not applicable: its transaction was rolled back and the result was recorded apart.</summary>
    Rejected,

    /// <summary>The terminal was revoked before the operation: nothing was applied or recorded, and the batch must stop.</summary>
    TerminalRevoked,
}

/// <summary>The outcome of one operation.</summary>
/// <param name="Kind">How it ended.</param>
/// <param name="Result">What the terminal receives.</param>
internal sealed record ExecutionOutcome(ExecutionKind Kind, OperationResult Result);
