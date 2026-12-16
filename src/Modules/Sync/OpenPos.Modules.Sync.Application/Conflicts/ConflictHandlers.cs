// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Conflicts;

/// <summary>
/// The conflict inbox (OFF-03): list, read and resolve. A resolution runs in the transaction of its command, so the customer merge, the alias and the
/// closing of the conflict happen together or not at all.
/// </summary>
/// <param name="store">The sync store.</param>
/// <param name="queries">The read side.</param>
/// <param name="merge">The customer merge contract.</param>
/// <param name="actor">The current caller.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The outbox publisher.</param>
/// <param name="clock">The clock.</param>
internal sealed class ConflictHandlers(
    ISyncStore store,
    ISyncConflictQueries queries,
    ICustomerMerge merge,
    ICurrentActor actor,
    IAuditLog audit,
    IEventBus events,
    IClock clock) :
    IQueryHandler<ListSyncConflictsQuery, CursorPage<SyncConflictDto>>,
    IQueryHandler<GetSyncConflictQuery, SyncConflictDto>,
    ICommandHandler<ResolveSyncConflictCommand, SyncConflictDto>
{
    private static readonly string[] Statuses = [SyncConflict.Open, SyncConflict.Resolved];

    private static readonly string[] Kinds =
    [
        SyncConflictKinds.TotalsMismatch,
        SyncConflictKinds.CustomerMissing,
        SyncConflictKinds.CouponOveruse,
        SyncConflictKinds.CustomerDuplicate,
    ];

    /// <inheritdoc />
    public async Task<Result<CursorPage<SyncConflictDto>>> Handle(ListSyncConflictsQuery query, CancellationToken cancellationToken)
    {
        var status = Normalize(query.Status);
        if (status is not null && !Statuses.Contains(status))
        {
            return SyncErrors.InvalidFilter("status", string.Join(", ", Statuses));
        }

        var kind = Normalize(query.Kind);
        if (kind is not null && !Kinds.Contains(kind))
        {
            return SyncErrors.InvalidFilter("kind", string.Join(", ", Kinds));
        }

        return await queries.ListAsync(status, kind, query.TerminalId, clock.UtcNow, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<SyncConflictDto>> Handle(GetSyncConflictQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, clock.UtcNow, cancellationToken) is { } dto ? dto : SyncErrors.ConflictNotFound();

    /// <inheritdoc />
    public async Task<Result<SyncConflictDto>> Handle(ResolveSyncConflictCommand command, CancellationToken cancellationToken)
    {
        var conflict = await store.FindConflictAsync(command.Id, cancellationToken);
        if (conflict is null)
        {
            return SyncErrors.ConflictNotFound();
        }

        var versionCheck = conflict.EnsureVersion(command.ExpectedVersion);
        if (versionCheck.IsFailure)
        {
            return versionCheck.Error;
        }

        var before = new { status = conflict.Status, resolution = conflict.Resolution };
        var now = clock.UtcNow;
        var target = command.MergeTargetId;
        MergeContact? requiredContact = null;
        var resolution = command.Resolution?.Trim().ToUpperInvariant();

        // A MERGE declares that both customers are the same person: it moves the document, phone and e-mail of the duplicate to the target, and a later
        // anonymization of the target erases the duplicate through that recorded merge. Neither target proves it is the same person: a chosen one is not
        // checked against the conflict, and the default one only holds a phone or an e-mail that the terminal typed. So every MERGE is a customer edit and
        // needs customers.update as well, whichever target it takes. Only an open conflict: a resolved one answers CONFLICT_ALREADY_RESOLVED from Resolve.
        if (conflict.Status == SyncConflict.Open && resolution == SyncResolutions.Merge && conflict.Kind == SyncConflictKinds.CustomerDuplicate
            && !actor.Permissions.Contains(PermissionCodes.CustomersUpdate))
        {
            return Error.From(ErrorCodes.Forbidden, detail: PermissionCodes.CustomersUpdate);
        }

        if (resolution == SyncResolutions.Merge && conflict.Kind == SyncConflictKinds.CustomerDuplicate && target is null)
        {
            // The default is the customer that held the phone or the e-mail when the conflict was raised: it may have changed or been merged since, so the
            // merge checks it still holds them under its row locks. A target the caller chose is taken as it is.
            // A redacted conflict no longer holds the phone or the e-mail to check it against, so there is no default: the caller must name the target.
            target = conflict.PiiRedactedAt is null ? ExistingCustomerOf(conflict.ServerVersion) : null;
            if (target is not null)
            {
                requiredContact = ContactOf(conflict.ClientVersion);
            }
        }

        if (conflict.Status == SyncConflict.Open && resolution == SyncResolutions.KeepClient && conflict.Kind == SyncConflictKinds.CustomerDuplicate && conflict.PiiRedactedAt is not null && (WithheldPhone(conflict.ServerVersion) || !HadNoPhone(conflict.ClientVersion)))
        {
            // Only an open conflict: a resolved one answers CONFLICT_ALREADY_RESOLVED from Resolve.
            // The phone to give the customer was part of the personal data that was redacted (withheld at creation, or sent by the terminal and removed since):
            // closing the conflict as KEEP_CLIENT would claim something that did not happen. Only a marker that says the terminal sent none lets it through.
            return SyncErrors.RedactedPhoneCannotBeKept();
        }

        var resolved = conflict.Resolve(command.Resolution, target, command.Note, actor.UserId, now);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        if (conflict.Kind == SyncConflictKinds.CustomerDuplicate)
        {
            var applied = await ApplyToCustomerAsync(conflict, requiredContact, cancellationToken);
            if (applied.IsFailure)
            {
                return applied.Error;
            }
        }

        store.SetExpectedVersion(conflict, command.ExpectedVersion);
        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "sync.conflict.resolved",
                "sync_conflict",
                conflict.Id.ToString(),
                Before: before,
                After: new { status = conflict.Status, resolution = conflict.Resolution, merge_target_id = conflict.MergeTargetId, conflict.Note, conflict.Kind, terminal_id = conflict.TerminalId }),
            cancellationToken);
        await events.PublishAsync(
            new SyncConflictResolved(conflict.Id, conflict.Kind, conflict.Resolution!, conflict.EntityType, conflict.EntityId, conflict.MergeTargetId, conflict.ResolvedBy),
            cancellationToken: cancellationToken);
        return SyncConflictDto.From(conflict, now);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    /// <summary>The customer that already held the phone (or the e-mail) of the customer created offline: where a merge goes by default.</summary>
    private static Guid? ExistingCustomerOf(string serverVersion)
    {
        using var document = JsonDocument.Parse(serverVersion);
        foreach (var property in new[] { "phone_customer_id", "email_customer_id" })
        {
            if (document.RootElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id))
            {
                return id;
            }
        }

        return null;
    }

    /// <summary>Whether the phone of the terminal was left out of the customer because another customer held it (<c>created_without</c> lists it).</summary>
    private static bool WithheldPhone(string serverVersion)
    {
        using var document = JsonDocument.Parse(serverVersion);
        return document.RootElement.TryGetProperty("created_without", out var fields)
            && fields.ValueKind == JsonValueKind.Array
            && fields.EnumerateArray().Any(field => field.ValueKind == JsonValueKind.String && field.GetString() == "phone");
    }

    /// <summary>Whether the redaction recorded that the terminal sent no phone (<c>had_phone</c> is explicitly false); a conflict without the marker is unknown, not "no".</summary>
    private static bool HadNoPhone(string clientVersion)
    {
        using var document = JsonDocument.Parse(clientVersion);
        return document.RootElement.TryGetProperty(ConflictRedaction.HadPhoneMarker, out var value) && value.ValueKind == JsonValueKind.False;
    }

    private static MergeContact ContactOf(string clientVersion)
    {
        using var document = JsonDocument.Parse(clientVersion);
        return new MergeContact(ReadText(document.RootElement, "phone"), ReadText(document.RootElement, "email"));
    }

    private static string? ReadText(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private async Task<Result> ApplyToCustomerAsync(SyncConflict conflict, MergeContact? requiredContact, CancellationToken cancellationToken)
    {
        switch (conflict.Resolution)
        {
            case SyncResolutions.Merge:
                if (conflict.MergeTargetId is not { } target)
                {
                    return SyncErrors.MergeTargetRequired();
                }

                var merged = await merge.MergeAsync(conflict.EntityId, target, requiredContact, cancellationToken);
                if (merged.IsFailure)
                {
                    return merged.Error;
                }

                // Later pushes that still carry the id the terminal generated reach the customer that stays (OFF-02 RN-10), and so do the ids that already
                // pointed at the duplicate: they would otherwise end on an archived customer. The alias of the duplicate itself may already point at another
                // customer (a push that matched it earlier): it follows the merge too.
                await store.RepointAliasesAsync(SyncIdAlias.CustomerType, conflict.EntityId, target, cancellationToken);
                await store.PointAliasAsync(SyncIdAlias.CustomerType, conflict.EntityId, target, cancellationToken);
                if (await store.ResolveAliasAsync(SyncIdAlias.CustomerType, conflict.EntityId, cancellationToken) is null)
                {
                    store.Add(SyncIdAlias.Create(SyncIdAlias.CustomerType, conflict.EntityId, target));
                }

                return Result.Success();

            case SyncResolutions.KeepClient:
                return await KeepClientPhoneAsync(conflict, cancellationToken);

            default:
                // KEEP_SERVER: the customer stays without the phone.
                return Result.Success();
        }
    }

    private async Task<Result> KeepClientPhoneAsync(SyncConflict conflict, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(conflict.ClientVersion);
        if (document.RootElement.TryGetProperty("phone", out var phone) && phone.ValueKind == JsonValueKind.String && phone.GetString() is { Length: > 0 } number)
        {
            return await merge.SetPhoneAsync(conflict.EntityId, number, cancellationToken);
        }

        return Result.Success();
    }
}
