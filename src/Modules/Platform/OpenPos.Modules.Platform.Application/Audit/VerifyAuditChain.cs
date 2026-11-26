// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Walks the audit hash chain (optionally restricted to a date range) and reports the first broken link (SEG-01 RN-4).</summary>
public sealed record VerifyAuditChainQuery(DateTimeOffset? From, DateTimeOffset? To) : IQuery<AuditChainVerification>;

public sealed class VerifyAuditChainQueryValidator : FluentValidation.AbstractValidator<VerifyAuditChainQuery>
{
    public VerifyAuditChainQueryValidator()
    {
        RuleFor(q => q.To)
            .Must((q, to) => to >= q.From)
            .When(q => q.From is not null && q.To is not null)
            .WithMessage("'to' must not be earlier than 'from'");
    }
}

internal sealed class VerifyAuditChainQueryHandler(IAuditChainVerifier verifier) : IQueryHandler<VerifyAuditChainQuery, AuditChainVerification>
{
    public async Task<Result<AuditChainVerification>> Handle(VerifyAuditChainQuery query, CancellationToken cancellationToken) =>
        await verifier.VerifyAsync(query.From, query.To, cancellationToken);
}
