// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>Input rules of <see cref="ReportPrintStatusCommand"/>.</summary>
internal sealed class ReportPrintStatusCommandValidator : AbstractValidator<ReportPrintStatusCommand>
{
    /// <summary>Initializes the rules.</summary>
    public ReportPrintStatusCommandValidator()
    {
        RuleFor(command => command.Status).Must(status => PrintStatuses.IsReportable(status?.Trim().ToUpperInvariant())).WithMessage("must be PRINTED or FAILED");
        RuleFor(command => command.Error).MaximumLength(500);
    }
}
