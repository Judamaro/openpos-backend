// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Setup;

/// <summary>Validates the shape of <see cref="CompleteSetupCommand"/>.</summary>
internal sealed partial class CompleteSetupCommandValidator : AbstractValidator<CompleteSetupCommand>
{
    /// <summary>Initializes the rules.</summary>
    public CompleteSetupCommandValidator()
    {
        RuleFor(command => command.Business).NotNull();
        RuleFor(command => command.Admin).NotNull();

        When(command => command.Business is not null, () =>
        {
            RuleFor(command => command.Business.LegalName).NotEmpty().MaximumLength(200);
            RuleFor(command => command.Business.TaxId).NotEmpty().MaximumLength(30);
            RuleFor(command => command.Business.CountryCode).NotEmpty().Length(2);
            RuleFor(command => command.Business.BaseCurrency).NotEmpty().Length(3);
            RuleFor(command => command.Business.Timezone).NotEmpty();
        });

        When(command => command.Admin is not null, () =>
        {
            RuleFor(command => command.Admin.Username).NotEmpty().MaximumLength(64);
            RuleFor(command => command.Admin.FullName).NotEmpty().MaximumLength(200);
            RuleFor(command => command.Admin.Password).NotEmpty().MaximumLength(1024);
        });

        When(command => command.Register?.TicketPrefix is not null, () =>
            RuleFor(command => command.Register!.TicketPrefix!).Matches(PrefixRegex()).WithMessage("must be 1 to 10 letters, digits or dashes"));
    }

    [GeneratedRegex("^[A-Za-z0-9-]{1,10}$")]
    private static partial Regex PrefixRegex();
}
