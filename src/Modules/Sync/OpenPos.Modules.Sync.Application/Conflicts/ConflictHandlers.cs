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
        var resolution = command.Resolution?.Trim().ToUpperInvariant();
        if (resolution == SyncResolutions.Merge && conflict.Kind == SyncConflictKinds.CustomerDuplicate)
        {
            if (target is null)
            {
                // The default is the customer that held the phone or the e-mail when the conflict was raised: it may have changed or been merged since.
                target = ExistingCustomerOf(conflict.ServerVersion);
                if (target is { } candidate && !await HoldsContactAsync(candidate, conflict.ClientVersion, cancellationToken))
                {
                    return SyncErrors.MergeDefaultTargetStale();
                }
            }
        }

        var resolved = conflict.Resolve(command.Resolution, target, command.Note, actor.UserId, now);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        if (conflict.Kind == SyncConflictKinds.CustomerDuplicate)
        {
            var applied = await ApplyToCustomerAsync(conflict, cancellationToken);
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

    private async Task<bool> HoldsContactAsync(Guid customerId, string clientVersion, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(clientVersion);
        return await merge.HoldsContactAsync(customerId, ReadText(document.RootElement, "phone"), ReadText(document.RootElement, "email"), cancellationToken);
    }

    private static string? ReadText(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private async Task<Result> ApplyToCustomerAsync(SyncConflict conflict, CancellationToken cancellationToken)
    {
        switch (conflict.Resolution)
        {
            case SyncResolutions.Merge:
                if (conflict.MergeTargetId is not { } target)
                {
                    return SyncErrors.MergeTargetRequired();
                }

                var merged = await merge.MergeAsync(conflict.EntityId, target, cancellationToken);
                if (merged.IsFailure)
                {
                    return merged.Error;
                }

                // Later pushes that still carry the id the terminal generated reach the customer that stays (OFF-02 RN-10), and so do the ids that already
                // pointed at the duplicate: they would otherwise end on an archived customer.
                await store.RepointAliasesAsync(SyncIdAlias.CustomerType, conflict.EntityId, target, cancellationToken);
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
