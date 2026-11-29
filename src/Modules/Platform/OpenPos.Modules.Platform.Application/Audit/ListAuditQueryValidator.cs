// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Validates that the range of the audit filters is not inverted.</summary>
internal sealed class ListAuditQueryValidator : AbstractValidator<ListAuditQuery>
{
    /// <summary>Initializes a new instance of the <see cref="ListAuditQueryValidator" /> class.</summary>
    public ListAuditQueryValidator() =>
        RuleFor(query => query.Filter.To)
            .Must((query, to) => to >= query.Filter.From)
            .When(query => query.Filter.From is not null && query.Filter.To is not null)
            .WithMessage("'to' must not be earlier than 'from'");
}
