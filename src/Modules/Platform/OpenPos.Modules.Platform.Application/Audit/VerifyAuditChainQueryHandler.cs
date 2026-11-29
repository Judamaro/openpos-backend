// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Handles <see cref="VerifyAuditChainQuery" /> by delegating the walk to the audit chain verifier.</summary>
/// <param name="verifier">The verifier that walks the chain.</param>
internal sealed class VerifyAuditChainQueryHandler(IAuditChainVerifier verifier) : IQueryHandler<VerifyAuditChainQuery, AuditChainVerification>
{
    /// <inheritdoc />
    public async Task<Result<AuditChainVerification>> Handle(VerifyAuditChainQuery query, CancellationToken cancellationToken) =>
        await verifier.VerifyAsync(query.From, query.To, cancellationToken);
}
