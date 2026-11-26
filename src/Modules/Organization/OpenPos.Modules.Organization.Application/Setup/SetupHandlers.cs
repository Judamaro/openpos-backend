// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.Modules.Organization.Application.Abstractions;
using OpenPos.Modules.Organization.Application.Services;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Organization.Domain;
using OpenPos.Modules.Platform.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Organization.Application.Setup;

public sealed record SetupStatusDto(bool SetupCompleted, IReadOnlyList<string> StepsPending);

public sealed record GetSetupStatusQuery : IQuery<SetupStatusDto>;

internal sealed class GetSetupStatusQueryHandler(ISystemStateStore state) : IQueryHandler<GetSetupStatusQuery, SetupStatusDto>
{
    public async Task<Result<SetupStatusDto>> Handle(GetSetupStatusQuery query, CancellationToken cancellationToken)
    {
        var completed = string.Equals(await state.GetAsync(SystemStateKeys.SetupCompleted, cancellationToken), "true", StringComparison.OrdinalIgnoreCase);
        return new SetupStatusDto(completed, completed ? [] : ["business", "admin", "branch"]);
    }
}

public sealed record SetupBusinessInput(
    string LegalName,
    string? TradeName,
    string TaxId,
    string? Address,
    string? City,
    string CountryCode,
    string BaseCurrency,
    string Timezone,
    string? Locale,
    bool? PricesIncludeTax,
    RoundingMode? RoundingMode,
    decimal? CashRoundingIncrement);

public sealed record SetupAdminInput(string Username, string FullName, string? Email, string Password, string? Pin);

public sealed record SetupBranchInput(string? Name, string? Address, string? Phone);

public sealed record SetupRegisterInput(string? Name, string? TicketPrefix);

public sealed record SetupDefaultTerminalDto(Guid TerminalId, string DeviceToken);

public sealed record SetupResultDto(bool SetupCompleted, Guid BranchId, Guid RegisterId, Guid AdminUserId, SetupDefaultTerminalDto Terminal);

/// <summary>
/// First-run wizard (CFG-01): in ONE transaction creates the business settings, the administrator (through the Identity contract), the
/// main branch, register "Caja 1" and a default terminal, then raises the setup flag that opens the SetupGate. Any failure rolls it all back.
/// </summary>
public sealed record CompleteSetupCommand(SetupBusinessInput Business, SetupAdminInput Admin, SetupBranchInput? Branch, SetupRegisterInput? Register)
    : ICommand<SetupResultDto>;

public sealed partial class CompleteSetupCommandValidator : AbstractValidator<CompleteSetupCommand>
{
    public CompleteSetupCommandValidator()
    {
        RuleFor(c => c.Business).NotNull();
        RuleFor(c => c.Admin).NotNull();
        When(c => c.Business is not null, () =>
        {
            RuleFor(c => c.Business.LegalName).NotEmpty().MaximumLength(200);
            RuleFor(c => c.Business.TaxId).NotEmpty().MaximumLength(30);
            RuleFor(c => c.Business.CountryCode).NotEmpty().Length(2);
            RuleFor(c => c.Business.BaseCurrency).NotEmpty().Length(3);
            RuleFor(c => c.Business.Timezone).NotEmpty();
        });
        When(c => c.Admin is not null, () =>
        {
            RuleFor(c => c.Admin.Username).NotEmpty().MaximumLength(64);
            RuleFor(c => c.Admin.FullName).NotEmpty().MaximumLength(200);
            RuleFor(c => c.Admin.Password).NotEmpty().MaximumLength(1024);
        });
        When(c => c.Register?.TicketPrefix is not null, () =>
            RuleFor(c => c.Register!.TicketPrefix!).Matches(PrefixRegex()).WithMessage("must be 1 to 10 letters, digits or dashes"));
    }

    [GeneratedRegex("^[A-Za-z0-9-]{1,10}$")]
    private static partial Regex PrefixRegex();
}

internal sealed class CompleteSetupCommandHandler(
    IOrganizationUnitOfWork unitOfWork,
    ISystemStateStore state,
    IBusinessSettingsRepository settingsRepository,
    IBranchRepository branches,
    IRegisterRepository registers,
    ITerminalRepository terminals,
    ICurrencyRepository currencies,
    IEnumerable<ITaxIdValidator> taxIdValidators,
    IIdentityProvisioning identity,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IClock clock,
    IAuditLog audit) : ICommandHandler<CompleteSetupCommand, SetupResultDto>
{
    public async Task<Result<SetupResultDto>> Handle(CompleteSetupCommand command, CancellationToken cancellationToken)
    {
        // Two concurrent wizards must not both pass the check below.
        await unitOfWork.LockSetupAsync(cancellationToken);
        var completed = string.Equals(await state.GetAsync(SystemStateKeys.SetupCompleted, cancellationToken), "true", StringComparison.OrdinalIgnoreCase);
        if (completed || await settingsRepository.GetAsync(cancellationToken) is not null)
        {
            return Error.From(ErrorCodes.SetupAlreadyCompleted);
        }

        var business = command.Business;
        var country = business.CountryCode.Trim().ToUpperInvariant();
        var currency = business.BaseCurrency.Trim().ToUpperInvariant();
        if (!await currencies.ExistsAsync(currency, cancellationToken))
        {
            return Error.Validation("business.base_currency", "is not an ISO 4217 currency", "unknown_currency");
        }

        var taxId = TaxIdValidation.Validate(taxIdValidators, country, business.TaxId);
        if (taxId.IsFailure)
        {
            return taxId.Error;
        }

        var settings = BusinessSettings.Create(
            business.LegalName,
            business.TradeName,
            taxId.Value,
            business.Address,
            business.City,
            country,
            currency,
            business.Timezone,
            business.Locale,
            business.PricesIncludeTax ?? true,
            business.RoundingMode ?? RoundingMode.HalfUp,
            business.CashRoundingIncrement);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        var branch = Branch.CreateMain(
            OrganizationDefaults.MainBranchCode,
            command.Branch?.Name is { Length: > 0 } branchName ? branchName : "Sucursal principal",
            command.Branch?.Address ?? business.Address,
            command.Branch?.Phone);
        var register = Register.Create(
            branch.Id,
            OrganizationDefaults.DefaultRegisterCode,
            command.Register?.Name is { Length: > 0 } registerName ? registerName : OrganizationDefaults.DefaultRegisterName,
            command.Register?.TicketPrefix is { Length: > 0 } prefix ? prefix : OrganizationDefaults.DefaultTicketPrefix);

        var deviceToken = generator.GenerateToken(32);
        var terminal = Terminal.Pair(register.Id, "Terminal 1", "unknown", hasher.Hash(deviceToken), clock.UtcNow);

        settingsRepository.Add(settings.Value);
        branches.Add(branch);
        registers.Add(register);
        terminals.Add(terminal);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var names = new[] { business.LegalName, business.TradeName ?? string.Empty }.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        var admin = await identity.CreateInitialAdminAsync(
            new CreateInitialAdminRequest(command.Admin.Username, command.Admin.FullName, command.Admin.Email, command.Admin.Password, command.Admin.Pin, names),
            cancellationToken);
        if (admin.IsFailure)
        {
            return admin.Error;
        }

        await state.SetAsync(SystemStateKeys.SetupCompleted, "true", cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "settings.setup.completed",
                "business_settings",
                settings.Value.Id.ToString(),
                After: new { settings.Value.LegalName, settings.Value.BaseCurrency, branch_id = branch.Id, register_id = register.Id, admin_user_id = admin.Value.UserId },
                ActorId: admin.Value.UserId,
                BranchId: branch.Id),
            cancellationToken);

        return new SetupResultDto(true, branch.Id, register.Id, admin.Value.UserId, new SetupDefaultTerminalDto(terminal.Id, deviceToken));
    }
}
