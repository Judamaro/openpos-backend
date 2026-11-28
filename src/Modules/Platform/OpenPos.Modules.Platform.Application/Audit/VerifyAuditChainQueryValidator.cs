// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Validates that the range of a <see cref="VerifyAuditChainQuery" /> is not inverted.</summary>
internal sealed class VerifyAuditChainQueryValidator : AbstractValidator<VerifyAuditChainQuery>
{
    /// <summary>Initializes a new instance of the <see cref="VerifyAuditChainQueryValidator" /> class.</summary>
    public VerifyAuditChainQueryValidator() =>
        RuleFor(query => query.To)
            .Must((query, to) => to >= query.From)
            .When(query => query.From is not null && query.To is not null)
            .WithMessage("'to' must not be earlier than 'from'");
}
