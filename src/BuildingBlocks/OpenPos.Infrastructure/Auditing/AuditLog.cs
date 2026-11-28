// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Auditing;

/// <summary>
/// Appends to the hash-chained <c>platform.audit_log</c>. A transaction-scoped advisory lock serializes writers so
/// each entry reads the hash of its predecessor reliably. Values are PAN-redacted before they are hashed or stored.
/// </summary>
/// <param name="session">Shared session; keeps the entry inside the current transaction.</param>
/// <param name="unitOfWork">Opens the transaction that scopes the chain lock when none is active.</param>
/// <param name="clock">Source of the entry timestamp.</param>
/// <param name="actor">Actor context recorded with the entry.</param>
internal sealed class AuditLog(IDbSession session, IUnitOfWork unitOfWork, IClock clock, ICurrentActor actor) : IAuditLog
{
    /// <summary>"OPOSAUDT" as a bigint: key of the audit-chain lock.</summary>
    public const long ChainLockKey = 0x4F504F5341554454;

    /// <inheritdoc />
    public async Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Action);

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        await session.ExecuteAsync("SELECT pg_advisory_xact_lock(@key)", new { key = ChainLockKey }, cancellationToken);

        var previousHash = await session.QueryFirstOrDefaultAsync<string>(
            "SELECT hash FROM platform.audit_log ORDER BY seq DESC LIMIT 1",
            cancellationToken: cancellationToken) ?? string.Empty;

        var input = new AuditHashInput(
            Guid.CreateVersion7(),
            AuditHasher.TruncateToMicroseconds(clock.UtcNow.UtcDateTime),
            entry.ActorId ?? actor.UserId,
            entry.AuthorizedBy ?? actor.OverrideGrant?.AuthorizedBy,
            entry.TerminalId ?? actor.TerminalId,
            entry.BranchId ?? actor.BranchId,
            PanRedactor.Redact(actor.Ip),
            PanRedactor.Redact(actor.UserAgent),
            PanRedactor.Redact(entry.Action),
            PanRedactor.Redact(entry.EntityType),
            PanRedactor.Redact(entry.EntityId),
            RedactedCanonical(entry.Before),
            RedactedCanonical(entry.After),
            PanRedactor.Redact(actor.RequestId));

        var hash = AuditHasher.ComputeHash(previousHash, AuditHasher.Canonical(input));

        await session.ExecuteAsync(
            """
            INSERT INTO platform.audit_log
                (id, created_at, actor_id, authorized_by, terminal_id, branch_id, ip, user_agent, action,
                 entity_type, entity_id, before, after, request_id, prev_hash, hash)
            VALUES
                (@Id, @CreatedAtUtc, @ActorId, @AuthorizedBy, @TerminalId, @BranchId, @Ip, @UserAgent, @Action,
                 @EntityType, @EntityId, CAST(@Before AS json), CAST(@After AS json), @RequestId, @prevHash, @hash)
            """,
            new
            {
                input.Id,
                input.CreatedAtUtc,
                input.ActorId,
                input.AuthorizedBy,
                input.TerminalId,
                input.BranchId,
                input.Ip,
                input.UserAgent,
                input.Action,
                input.EntityType,
                input.EntityId,
                input.Before,
                input.After,
                input.RequestId,
                prevHash = previousHash,
                hash,
            },
            cancellationToken);

        if (scope.IsOwner)
        {
            await scope.CommitAsync(cancellationToken);
        }
    }

    private static string? RedactedCanonical(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var node = value is JsonNode existing ? existing.DeepClone() : JsonSerializer.SerializeToNode(value, InternalJson.Options);
        return CanonicalJson.Canonicalize(RedactNode(node));
    }

    private static JsonNode? RedactNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                foreach (var key in jsonObject.Select(property => property.Key).ToList())
                {
                    var child = jsonObject[key];
                    var redacted = RedactNode(child);
                    if (!ReferenceEquals(child, redacted))
                    {
                        jsonObject[key] = redacted;
                    }
                }

                return jsonObject;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    var child = array[i];
                    var redacted = RedactNode(child);
                    if (!ReferenceEquals(child, redacted))
                    {
                        array[i] = redacted;
                    }
                }

                return array;
            case JsonValue jsonValue when jsonValue.TryGetValue<string>(out var text):
                return JsonValue.Create(PanRedactor.Redact(text));
            case JsonValue jsonValue when jsonValue.GetValueKind() == JsonValueKind.Number:
                var raw = jsonValue.ToJsonString();
                return SensitiveDataDetector.ContainsPan(raw) ? JsonValue.Create(PanRedactor.Redact(raw)) : jsonValue;
            default:
                return node;
        }
    }
}
