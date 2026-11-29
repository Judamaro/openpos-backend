// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Continuation of the dispatcher pipeline: invokes the next decorator or, at the end, the handler.</summary>
/// <typeparam name="TResponse">Payload type of the <see cref="Result{T}"/> produced by the request.</typeparam>
/// <returns>The result of the rest of the pipeline.</returns>
public delegate Task<Result<TResponse>> RequestHandlerDelegate<TResponse>();
