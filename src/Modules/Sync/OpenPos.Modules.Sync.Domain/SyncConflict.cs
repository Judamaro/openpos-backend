// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>A conflict an applied operation produced, for the inbox of OFF-03. The operation is applied; the conflict only asks for a decision.</summary>
public sealed class SyncConflict : AuditedRow
{
    /// <summary>The conflict is open.</summary>
    public const string Open = "OPEN";

    /// <summary>The conflict was resolved.</summary>
    public const string Resolved = "RESOLVED";

    /// <summary>Required by Entity Framework Core.</summary>
    private SyncConflict()
    {
    }

    /// <summary>Gets the conflict id.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the operation that produced it.</summary>
    public Guid OpId { get; private set; }

    /// <summary>Gets the kind, one of <see cref="SyncConflictKinds"/>.</summary>
    public string Kind { get; private set; } = string.Empty;

    /// <summary>Gets the type of the entity the conflict is about.</summary>
    public string EntityType { get; private set; } = string.Empty;

    /// <summary>Gets the entity the conflict is about.</summary>
    public Guid EntityId { get; private set; }

    /// <summary>Gets the terminal that sent the operation.</summary>
    public Guid TerminalId { get; private set; }

    /// <summary>Gets the user of the operation on the terminal, if known.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Gets what the client sent, as JSON.</summary>
    public string ClientVersion { get; private set; } = "{}";

    /// <summary>Gets what the server holds or computed, as JSON.</summary>
    public string ServerVersion { get; private set; } = "{}";

    /// <summary>Gets the status: <see cref="Open"/> or <see cref="Resolved"/>.</summary>
    public string Status { get; private set; } = Open;

    /// <summary>Gets the resolution chosen, once resolved.</summary>
    public string? Resolution { get; private set; }

    /// <summary>Gets the customer a merge resolved to.</summary>
    public Guid? MergeTargetId { get; private set; }

    /// <summary>Gets the note of the resolution.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets who resolved it.</summary>
    public Guid? ResolvedBy { get; private set; }

    /// <summary>Gets when it was resolved.</summary>
    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>Gets when the personal data of <see cref="ClientVersion"/> was redacted, or null while it is intact.</summary>
    public DateTimeOffset? PiiRedactedAt { get; private set; }

    /// <summary>Removes the personal data the conflict copied (ADR 0017 section 13). Only <c>CUSTOMER_DUPLICATE</c> carries any; a second call changes nothing.</summary>
    /// <param name="now">The current instant.</param>
    /// <returns>True when the conflict changed.</returns>
    public bool RedactPersonalData(DateTimeOffset now)
    {
        if (Kind != SyncConflictKinds.CustomerDuplicate || PiiRedactedAt is not null)
        {
            return false;
        }

        ClientVersion = ConflictRedaction.RedactClientVersion(ClientVersion);
        PiiRedactedAt = now;
        return true;
    }

    /// <summary>Gets whether the conflict is still open after the 48 hours of OFF-03 RN-6.</summary>
    /// <param name="now">The current instant.</param>
    /// <returns>True for an open conflict older than <see cref="SyncLimits.ConflictOverdue"/>.</returns>
    public bool IsOverdue(DateTimeOffset now) => Status == Open && now - CreatedAt > SyncLimits.ConflictOverdue;

    /// <summary>Compares the version sent by the client (<c>If-Match</c>) with the stored one.</summary>
    /// <param name="expectedVersion">The version the client believes the conflict has.</param>
    /// <returns>Success when they match, VERSION_MISMATCH otherwise.</returns>
    public Result EnsureVersion(int expectedVersion) =>
        Version == expectedVersion
            ? Result.Success()
            : Result.Failure(Error.From(ErrorCodes.VersionMismatch, detail: $"expected {expectedVersion}, current {Version}"));

    /// <summary>Closes the conflict with a resolution (OFF-03 RN-4). The effect on the customer is applied by the caller; this only checks the rules and records the decision.</summary>
    /// <param name="resolution">The resolution asked for.</param>
    /// <param name="mergeTargetId">The customer a MERGE goes to.</param>
    /// <param name="note">Why (required, 500 characters at most).</param>
    /// <param name="by">Who resolves it.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, CONFLICT_ALREADY_RESOLVED, RESOLUTION_NOT_ALLOWED or a validation error for the note.</returns>
    public Result Resolve(string? resolution, Guid? mergeTargetId, string? note, Guid? by, DateTimeOffset now)
    {
        if (Status == Resolved)
        {
            return Error.From(ErrorCodes.ConflictAlreadyResolved, detail: "The conflict was already resolved");
        }

        var chosen = resolution?.Trim().ToUpperInvariant();
        if (chosen is null || !SyncResolutions.AllowedFor(Kind).Contains(chosen))
        {
            return Error.From(ErrorCodes.ResolutionNotAllowed, detail: $"{Kind} accepts: {string.Join(", ", SyncResolutions.AllowedFor(Kind))}");
        }

        var trimmed = note?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return Error.Validation("note", "is required", "required");
        }

        if (trimmed.Length > SyncLimits.MaxConflictNoteLength)
        {
            return Error.Validation("note", $"must not exceed {SyncLimits.MaxConflictNoteLength} characters", "too_long");
        }

        Status = Resolved;
        Resolution = chosen;
        MergeTargetId = chosen == SyncResolutions.Merge ? mergeTargetId : null;
        Note = trimmed;
        ResolvedBy = by;
        ResolvedAt = now;
        return Result.Success();
    }

    /// <summary>Opens a conflict.</summary>
    /// <param name="opId">The operation.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="entityType">The type of entity.</param>
    /// <param name="entityId">The entity.</param>
    /// <param name="terminalId">The terminal.</param>
    /// <param name="userId">The user of the operation.</param>
    /// <param name="clientVersion">What the client sent, as JSON.</param>
    /// <param name="serverVersion">What the server holds, as JSON.</param>
    /// <returns>The open conflict.</returns>
    public static SyncConflict Raise(Guid opId, string kind, string entityType, Guid entityId, Guid terminalId, Guid? userId, string clientVersion, string serverVersion) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            OpId = opId,
            Kind = kind,
            EntityType = entityType,
            EntityId = entityId,
            TerminalId = terminalId,
            UserId = userId,
            ClientVersion = clientVersion,
            ServerVersion = serverVersion,
            Status = Open,
        };
}

/// <summary>The redaction of the personal data a conflict copied from the terminal.</summary>
public static class ConflictRedaction
{
    /// <summary>The fields of <c>client_version</c> of a CUSTOMER_DUPLICATE conflict that are personal data.</summary>
    public static readonly IReadOnlyList<string> PersonalFields = ["name", "document_type", "document_number", "phone", "email"];

    /// <summary>The non-personal marker the redaction leaves in <c>client_version</c>: whether the terminal sent a phone (the field itself is gone).</summary>
    public const string HadPhoneMarker = "had_phone";

    /// <summary>
    /// Sets the personal fields to null and keeps the rest (the shape and the id) as it was. It adds <see cref="HadPhoneMarker"/> with whether the phone was non-empty,
    /// so that KEEP_CLIENT, which re-assigns that phone, can tell afterwards whether it would have anything to assign.
    /// </summary>
    /// <param name="clientVersion">The JSON of <c>client_version</c>.</param>
    /// <returns>The redacted JSON; anything that is not a JSON object comes back unchanged.</returns>
    public static string RedactClientVersion(string clientVersion)
    {
        if (System.Text.Json.Nodes.JsonNode.Parse(clientVersion) is not System.Text.Json.Nodes.JsonObject root)
        {
            return clientVersion;
        }

        root[HadPhoneMarker] = root["phone"] is System.Text.Json.Nodes.JsonValue { } phone
            && phone.TryGetValue<string>(out var number) && !string.IsNullOrEmpty(number);
        foreach (var field in PersonalFields)
        {
            if (root.ContainsKey(field))
            {
                root[field] = null;
            }
        }

        return root.ToJsonString();
    }
}

/// <summary>The resolutions of a conflict (OFF-03 RN-4).</summary>
public static class SyncResolutions
{
    /// <summary>Keep what the client sent.</summary>
    public const string KeepClient = "KEEP_CLIENT";

    /// <summary>Keep what the server holds.</summary>
    public const string KeepServer = "KEEP_SERVER";

    /// <summary>Merge the customer created offline into an existing one.</summary>
    public const string Merge = "MERGE";

    /// <summary>Close the conflict without changing anything.</summary>
    public const string Discard = "DISCARD";

    /// <summary>Gets every resolution.</summary>
    public static readonly IReadOnlyList<string> All = [KeepClient, KeepServer, Merge, Discard];

    /// <summary>Gets the resolutions a kind of conflict accepts.</summary>
    /// <param name="kind">The kind of conflict.</param>
    /// <returns>The allowed resolutions (none for an unknown kind).</returns>
    public static IReadOnlyList<string> AllowedFor(string kind) =>
        kind switch
        {
            SyncConflictKinds.TotalsMismatch or SyncConflictKinds.CouponOveruse or SyncConflictKinds.CustomerMissing => [KeepClient, Discard],
            SyncConflictKinds.CustomerDuplicate => [Merge, KeepClient, KeepServer],
            _ => [],
        };
}

/// <summary>The kinds of conflict the application of an operation can open (OFF-03 RN-3).</summary>
public static class SyncConflictKinds
{
    /// <summary>The total of the sale does not match the recalculation.</summary>
    public const string TotalsMismatch = "TOTALS_MISMATCH";

    /// <summary>The customer of the sale does not exist.</summary>
    public const string CustomerMissing = "CUSTOMER_MISSING";

    /// <summary>The coupon went beyond its maximum uses.</summary>
    public const string CouponOveruse = "COUPON_OVERUSE";

    /// <summary>The customer shares the phone of an existing one.</summary>
    public const string CustomerDuplicate = "CUSTOMER_DUPLICATE";
}
