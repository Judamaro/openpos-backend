// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenPos.Application.Abstractions.Idempotency;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Json;
using OpenPos.Infrastructure.Persistence;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Messaging;

/// <summary>
/// Makes <see cref="IIdempotentCommand"/>s safe to retry. Same key and same canonical body replays the stored response;
/// same key with a different body is <c>IDEMPOTENCY_CONFLICT</c>. The key is recorded in the same transaction as the
/// command, serialized per key with an advisory lock, so a retry can never observe a half-done command.
/// </summary>
internal sealed class IdempotencyDecorator<TRequest, TResponse>(IIdempotencyStore store, IUnitOfWork unitOfWork, IDbSession session)
    : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    public async Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not IIdempotentCommand { IdempotencyKey: { Length: > 0 } key })
        {
            return await next();
        }

        var hash = RequestHasher.Hash(request);
        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        await session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key }, cancellationToken);

        var check = await store.CheckAsync(key, hash, cancellationToken);
        switch (check.Outcome)
        {
            case IdempotencyOutcome.Conflict:
                return Error.From(ErrorCodes.IdempotencyConflict, detail: "The Idempotency-Key was already used with a different request body");
            case IdempotencyOutcome.Replay:
                var replayed = JsonSerializer.Deserialize<TResponse>(check.Record!.ResponseBody, InternalJson.Options);
                return replayed is null ? Result<TResponse>.Failure(Error.From(ErrorCodes.InternalError)) : Result<TResponse>.Success(replayed);
        }

        var result = await next();
        if (result.IsFailure)
        {
            return result;
        }

        await store.SaveAsync(key, hash, 200, JsonSerializer.Serialize(result.Value, InternalJson.Options), cancellationToken);
        if (scope.IsOwner)
        {
            await scope.CommitAsync(cancellationToken);
        }

        return result;
    }
}

/// <summary>SHA-256 over the request type and its canonical JSON, excluding the idempotency key itself.</summary>
internal static class RequestHasher
{
    public static string Hash(object request)
    {
        var node = JsonSerializer.SerializeToNode(request, request.GetType(), InternalJson.Options) as JsonObject ?? [];
        foreach (var property in request.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.Name == nameof(IIdempotentCommand.IdempotencyKey))
            {
                node.Remove(InternalJson.Options.PropertyNamingPolicy?.ConvertName(property.Name) ?? property.Name);
            }
        }

        var canonical = request.GetType().FullName + "|" + CanonicalJson.Canonicalize(node);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
