// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Setup;

/// <summary>Handler of <see cref="GetSetupStatusQuery"/>.</summary>
/// <param name="state">System state store.</param>
internal sealed class GetSetupStatusQueryHandler(ISystemStateStore state) : IQueryHandler<GetSetupStatusQuery, SetupStatusDto>
{
    /// <inheritdoc />
    public async Task<Result<SetupStatusDto>> Handle(GetSetupStatusQuery query, CancellationToken cancellationToken)
    {
        var completed = string.Equals(await state.GetAsync(SystemStateKeys.SetupCompleted, cancellationToken), "true", StringComparison.OrdinalIgnoreCase);
        return new SetupStatusDto(completed, completed ? [] : ["business", "admin", "branch"]);
    }
}

/// <summary>Handler of <see cref="CompleteSetupCommand"/>.</summary>
/// <param name="unitOfWork">Persists the changes and serializes concurrent wizards.</param>
/// <param name="state">System state store.</param>
/// <param name="settingsRepository">Business settings repository.</param>
/// <param name="branches">Branch repository.</param>
/// <param name="registers">Register repository.</param>
/// <param name="terminals">Terminal repository.</param>
/// <param name="currencies">Currency reference data.</param>
/// <param name="taxIdValidators">Registered tax id validators.</param>
/// <param name="identity">Creates the initial administrator through the Identity contract.</param>
/// <param name="generator">Generates the device token.</param>
/// <param name="hasher">Hashes the device token.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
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
    /// <inheritdoc />
    public async Task<Result<SetupResultDto>> Handle(CompleteSetupCommand command, CancellationToken cancellationToken)
    {
        // Two concurrent wizards must not both pass the check below.
        await unitOfWork.LockSetupAsync(cancellationToken);
        var completed = string.Equals(await state.GetAsync(SystemStateKeys.SetupCompleted, cancellationToken), "true", StringComparison.OrdinalIgnoreCase);
        if (completed || await settingsRepository.GetAsync(cancellationToken) is not null)
        {
            return BusinessSettingsErrors.SetupAlreadyCompleted();
        }

        var business = command.Business;
        var country = business.CountryCode.Trim().ToUpperInvariant();
        var currency = business.BaseCurrency.Trim().ToUpperInvariant();
        if (!await currencies.ExistsAsync(currency, cancellationToken))
        {
            return CurrencyErrors.NotIso4217("business.base_currency");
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

        var names = new[] { business.LegalName, business.TradeName ?? string.Empty }.Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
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
