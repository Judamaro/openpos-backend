// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Contracts.Events;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Events;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Application.Taxes;

// ---------------------------------------------------------------------------------------------------- rates

public sealed record ListTaxRatesQuery : IQuery<IReadOnlyList<TaxRateDto>>;

public sealed record GetTaxRateQuery(Guid Id) : IQuery<TaxRateDto>;

public sealed record CreateTaxRateCommand(string Name, TaxRateType Type, decimal Rate, bool IsCompound, string? FiscalCode, DateOnly? ValidFrom, DateOnly? ValidTo) : ICommand<TaxRateDto>;

public sealed record UpdateTaxRateCommand(Guid Id, int ExpectedVersion, TaxRatePatch Patch) : ICommand<TaxRateDto>;

public sealed record DeleteTaxRateCommand(Guid Id) : ICommand;

public sealed class CreateTaxRateCommandValidator : AbstractValidator<CreateTaxRateCommand>
{
    public CreateTaxRateCommandValidator() => RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
}

internal sealed class TaxRateHandlers(ITaxRateRepository rates, ICatalogUnitOfWork unitOfWork, IAuditLog audit, IEventBus events) :
    IQueryHandler<ListTaxRatesQuery, IReadOnlyList<TaxRateDto>>,
    IQueryHandler<GetTaxRateQuery, TaxRateDto>,
    ICommandHandler<CreateTaxRateCommand, TaxRateDto>,
    ICommandHandler<UpdateTaxRateCommand, TaxRateDto>,
    ICommandHandler<DeleteTaxRateCommand, Unit>
{
    public async Task<Result<IReadOnlyList<TaxRateDto>>> Handle(ListTaxRatesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<TaxRateDto>>.Success((await rates.ListAsync(cancellationToken)).Select(TaxRateDto.From).ToList());

    public async Task<Result<TaxRateDto>> Handle(GetTaxRateQuery query, CancellationToken cancellationToken) =>
        await rates.GetAsync(query.Id, cancellationToken) is { } rate ? TaxRateDto.From(rate) : Error.NotFound("Tax rate not found");

    public async Task<Result<TaxRateDto>> Handle(CreateTaxRateCommand command, CancellationToken cancellationToken)
    {
        var created = TaxRate.Create(command.Name, command.Type, command.Rate, command.IsCompound, command.FiscalCode, command.ValidFrom, command.ValidTo);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var overlap = TaxRate.EnsureNoOverlap(created.Value, await rates.ListAsync(cancellationToken));
        if (overlap.IsFailure)
        {
            return overlap.Error;
        }

        rates.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("tax.rate.created", "tax_rate", created.Value.Id.ToString(), After: TaxRateDto.From(created.Value)), cancellationToken);
        await events.PublishAsync(new TaxRateUpdated(created.Value.Id, created.Value.Name, "created", []), cancellationToken: cancellationToken);
        return TaxRateDto.From(created.Value);
    }

    public async Task<Result<TaxRateDto>> Handle(UpdateTaxRateCommand command, CancellationToken cancellationToken)
    {
        var rate = await rates.GetAsync(command.Id, cancellationToken);
        if (rate is null)
        {
            return Error.NotFound("Tax rate not found");
        }

        var version = rate.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = TaxRateDto.From(rate);
        var changes = rate.Update(command.Patch);
        if (changes.IsFailure)
        {
            return changes.Error;
        }

        var overlap = TaxRate.EnsureNoOverlap(rate, await rates.ListAsync(cancellationToken));
        if (overlap.IsFailure)
        {
            return overlap.Error;
        }

        if (changes.Value.Count > 0)
        {
            unitOfWork.SetExpectedVersion(rate, command.ExpectedVersion);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(new AuditEntry("tax.rate.updated", "tax_rate", rate.Id.ToString(), Before: before, After: TaxRateDto.From(rate)), cancellationToken);
            await events.PublishAsync(new TaxRateUpdated(rate.Id, rate.Name, "updated", changes.Value), cancellationToken: cancellationToken);
        }

        return TaxRateDto.From(rate);
    }

    public async Task<Result<Unit>> Handle(DeleteTaxRateCommand command, CancellationToken cancellationToken)
    {
        var rate = await rates.GetAsync(command.Id, cancellationToken);
        if (rate is null)
        {
            return Error.NotFound("Tax rate not found");
        }

        if (await rates.IsInAnyProfileAsync(rate.Id, cancellationToken))
        {
            return Error.From(ErrorCodes.TaxProfileInUse, detail: "The rate belongs to a tax profile; remove it from the profile or deactivate the rate instead");
        }

        rates.Remove(rate);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("tax.rate.deleted", "tax_rate", rate.Id.ToString(), Before: TaxRateDto.From(rate)), cancellationToken);
        await events.PublishAsync(new TaxRateUpdated(rate.Id, rate.Name, "deleted", []), cancellationToken: cancellationToken);
        return Unit.Value;
    }
}

// ---------------------------------------------------------------------------------------------------- profiles

public sealed record ListTaxProfilesQuery : IQuery<IReadOnlyList<TaxProfileDto>>;

public sealed record GetTaxProfileQuery(Guid Id) : IQuery<TaxProfileDto>;

public sealed record CreateTaxProfileCommand(string Name, IReadOnlyList<Guid>? RateIds, bool? IsDefault) : ICommand<TaxProfileDto>;

public sealed record UpdateTaxProfileCommand(Guid Id, int ExpectedVersion, string? Name, IReadOnlyList<Guid>? RateIds, bool? IsDefault, TaxStatus? Status) : ICommand<TaxProfileDto>;

public sealed record DeleteTaxProfileCommand(Guid Id) : ICommand;

public sealed record ImportTaxTemplateCommand(string Template) : ICommand<TaxTemplateImportDto>;

internal sealed class TaxProfileHandlers(
    ITaxProfileRepository profiles,
    ITaxRateRepository rates,
    ICatalogUnitOfWork unitOfWork,
    IEnumerable<ITaxTemplateProvider> templates,
    IAuditLog audit,
    IEventBus events) :
    IQueryHandler<ListTaxProfilesQuery, IReadOnlyList<TaxProfileDto>>,
    IQueryHandler<GetTaxProfileQuery, TaxProfileDto>,
    ICommandHandler<CreateTaxProfileCommand, TaxProfileDto>,
    ICommandHandler<UpdateTaxProfileCommand, TaxProfileDto>,
    ICommandHandler<DeleteTaxProfileCommand, Unit>,
    ICommandHandler<ImportTaxTemplateCommand, TaxTemplateImportDto>
{
    public async Task<Result<IReadOnlyList<TaxProfileDto>>> Handle(ListTaxProfilesQuery query, CancellationToken cancellationToken)
    {
        var all = (await rates.ListAsync(cancellationToken)).ToDictionary(r => r.Id);
        return Result<IReadOnlyList<TaxProfileDto>>.Success((await profiles.ListAsync(cancellationToken)).Select(p => TaxProfileDto.From(p, all)).ToList());
    }

    public async Task<Result<TaxProfileDto>> Handle(GetTaxProfileQuery query, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetAsync(query.Id, cancellationToken);
        return profile is null ? Error.NotFound("Tax profile not found") : TaxProfileDto.From(profile, await RatesById(cancellationToken));
    }

    public async Task<Result<TaxProfileDto>> Handle(CreateTaxProfileCommand command, CancellationToken cancellationToken)
    {
        var rateIds = command.RateIds ?? [];
        var known = await RatesById(cancellationToken);
        if (rateIds.Any(id => !known.ContainsKey(id)))
        {
            return Error.Validation("rate_ids", "one or more rates do not exist", "unknown_rate");
        }

        // The first profile of the business becomes the default.
        var makeDefault = command.IsDefault == true || await profiles.GetDefaultAsync(cancellationToken) is null;
        var created = TaxProfile.Create(command.Name, rateIds, makeDefault);
        if (created.IsFailure)
        {
            return created.Error;
        }

        if (makeDefault)
        {
            await profiles.ClearDefaultExceptAsync(created.Value.Id, cancellationToken);
        }

        profiles.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await Record("created", created.Value, null, cancellationToken);
        return TaxProfileDto.From(created.Value, known);
    }

    public async Task<Result<TaxProfileDto>> Handle(UpdateTaxProfileCommand command, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetAsync(command.Id, cancellationToken);
        if (profile is null)
        {
            return Error.NotFound("Tax profile not found");
        }

        var version = profile.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var known = await RatesById(cancellationToken);
        var before = TaxProfileDto.From(profile, known);

        if (command.Name is not null && profile.Rename(command.Name) is { IsFailure: true } renamed)
        {
            return renamed.Error;
        }

        if (command.RateIds is not null)
        {
            if (command.RateIds.Any(id => !known.ContainsKey(id)))
            {
                return Error.Validation("rate_ids", "one or more rates do not exist", "unknown_rate");
            }

            if (profile.SetRates(command.RateIds) is { IsFailure: true } set)
            {
                return set.Error;
            }
        }

        if (command.IsDefault == false && profile.ClearDefault() is { IsFailure: true } clear)
        {
            return clear.Error;
        }

        if (command.IsDefault == true && !profile.IsDefault)
        {
            await profiles.ClearDefaultExceptAsync(profile.Id, cancellationToken);
            profile.MakeDefault();
        }

        if (command.Status == TaxStatus.Inactive && profile.Status == TaxStatus.Active && profile.Deactivate() is { IsFailure: true } off)
        {
            return off.Error;
        }

        if (command.Status == TaxStatus.Active)
        {
            profile.Activate();
        }

        unitOfWork.SetExpectedVersion(profile, command.ExpectedVersion);
        unitOfWork.Touch(profile);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await Record("updated", profile, before, cancellationToken);
        return TaxProfileDto.From(profile, known);
    }

    public async Task<Result<Unit>> Handle(DeleteTaxProfileCommand command, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetAsync(command.Id, cancellationToken);
        if (profile is null)
        {
            return Error.NotFound("Tax profile not found");
        }

        if (profile.IsDefault)
        {
            return Error.From(ErrorCodes.DefaultProfileRequired, detail: "The default profile cannot be deleted; designate another default first");
        }

        if (await profiles.IsInUseAsync(profile.Id, cancellationToken))
        {
            return Error.From(ErrorCodes.TaxProfileInUse, detail: "The profile is assigned to categories or products; deactivate it instead of deleting it");
        }

        var known = await RatesById(cancellationToken);
        var before = TaxProfileDto.From(profile, known);
        profiles.Remove(profile);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("tax.profile.deleted", "tax_profile", profile.Id.ToString(), Before: before), cancellationToken);
        await events.PublishAsync(new TaxProfileUpdated(profile.Id, profile.Name, "deleted", profile.RateIds, false), cancellationToken: cancellationToken);
        return Unit.Value;
    }

    /// <summary>Idempotent: rates and profiles that already exist (by lineage + rate, by name) are skipped.</summary>
    public async Task<Result<TaxTemplateImportDto>> Handle(ImportTaxTemplateCommand command, CancellationToken cancellationToken)
    {
        var provider = templates.FirstOrDefault(t => string.Equals(t.Code, command.Template, StringComparison.OrdinalIgnoreCase));
        if (provider is null)
        {
            return Error.Validation("template", $"unknown template '{command.Template}'; available: {string.Join(", ", templates.Select(t => t.Code))}", "unknown_template");
        }

        var template = provider.Build();
        var existingRates = (await rates.ListAsync(cancellationToken)).ToList();
        var existingProfiles = (await profiles.ListAsync(cancellationToken)).ToList();
        var byName = new Dictionary<string, TaxRate>(StringComparer.OrdinalIgnoreCase);
        int ratesCreated = 0, profilesCreated = 0, skipped = 0;

        foreach (var spec in template.Rates)
        {
            var match = existingRates.FirstOrDefault(r =>
                r.Lineage == TaxRate.LineageOf(spec.Name, spec.FiscalCode) && r.Rate == spec.Rate && r.Type == spec.Type);
            if (match is not null)
            {
                byName[spec.Name] = match;
                skipped++;
                continue;
            }

            var created = TaxRate.Create(spec.Name, spec.Type, spec.Rate, spec.IsCompound, spec.FiscalCode, null, null);
            if (created.IsFailure)
            {
                return created.Error;
            }

            var overlap = TaxRate.EnsureNoOverlap(created.Value, existingRates);
            if (overlap.IsFailure)
            {
                return overlap.Error;
            }

            rates.Add(created.Value);
            existingRates.Add(created.Value);
            byName[spec.Name] = created.Value;
            ratesCreated++;
            await events.PublishAsync(new TaxRateUpdated(created.Value.Id, created.Value.Name, "created", []), cancellationToken: cancellationToken);
        }

        var hasDefault = existingProfiles.Any(p => p.IsDefault);
        Guid? defaultId = existingProfiles.FirstOrDefault(p => p.IsDefault)?.Id;
        foreach (var spec in template.Profiles)
        {
            if (existingProfiles.Any(p => string.Equals(p.Name, spec.Name, StringComparison.OrdinalIgnoreCase)))
            {
                skipped++;
                continue;
            }

            var makeDefault = !hasDefault && string.Equals(spec.Name, template.DefaultProfileName, StringComparison.OrdinalIgnoreCase);
            var created = TaxProfile.Create(spec.Name, [.. spec.RateNames.Select(n => byName[n].Id)], makeDefault);
            if (created.IsFailure)
            {
                return created.Error;
            }

            profiles.Add(created.Value);
            profilesCreated++;
            if (makeDefault)
            {
                hasDefault = true;
                defaultId = created.Value.Id;
            }

            await events.PublishAsync(new TaxProfileUpdated(created.Value.Id, created.Value.Name, "created", created.Value.RateIds, makeDefault), cancellationToken: cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("tax.template.imported", "tax_profile", null, After: new { template = provider.Code, rates_created = ratesCreated, profiles_created = profilesCreated }),
            cancellationToken);
        return new TaxTemplateImportDto(provider.Code, ratesCreated, profilesCreated, skipped, defaultId);
    }

    private async Task<IReadOnlyDictionary<Guid, TaxRate>> RatesById(CancellationToken cancellationToken) =>
        (await rates.ListAsync(cancellationToken)).ToDictionary(r => r.Id);

    private async Task Record(string change, TaxProfile profile, TaxProfileDto? before, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry($"tax.profile.{change}", "tax_profile", profile.Id.ToString(), Before: before, After: new { profile.Name, profile.IsDefault, status = profile.Status, rate_ids = profile.RateIds }),
            cancellationToken);
        await events.PublishAsync(new TaxProfileUpdated(profile.Id, profile.Name, change, profile.RateIds, profile.IsDefault), cancellationToken: cancellationToken);
    }
}

/// <summary>Colombian template (DIAN): IVA 19 %, IVA 5 %, Exento, Excluido (no rate) and INC 8 %. IVA is fiscal code 01, INC 04.</summary>
public sealed class CoDianTaxTemplateProvider : ITaxTemplateProvider
{
    public string Code => "co-dian";

    public TaxTemplate Build() => new(
        [
            new("IVA 19%", TaxRateType.Percent, 19m, false, "01"),
            new("IVA 5%", TaxRateType.Percent, 5m, false, "01"),
            new("Exento 0%", TaxRateType.Percent, 0m, false, "01"),
            new("INC 8%", TaxRateType.Percent, 8m, false, "04"),
        ],
        [
            new("IVA 19%", ["IVA 19%"]),
            new("IVA 5%", ["IVA 5%"]),
            new("Exento", ["Exento 0%"]),
            new("Excluido", []),
            new("INC 8%", ["INC 8%"]),
        ],
        "IVA 19%");
}

public sealed record GetEffectiveTaxQuery(Guid ProductId, DateTimeOffset? At) : IQuery<EffectiveTaxDto>;

internal sealed class GetEffectiveTaxQueryHandler(ITaxResolutionService resolver, IClock clock) : IQueryHandler<GetEffectiveTaxQuery, EffectiveTaxDto>
{
    public async Task<Result<EffectiveTaxDto>> Handle(GetEffectiveTaxQuery query, CancellationToken cancellationToken)
    {
        var at = query.At ?? clock.UtcNow;
        var result = await resolver.ResolveForProductAsync(query.ProductId, at, cancellationToken);
        if (result is null)
        {
            return Error.NotFound("Product not found");
        }

        var profile = result.Profile;
        return new EffectiveTaxDto(
            query.ProductId,
            at,
            result.LocalDate,
            profile?.ProfileId,
            profile?.ProfileName,
            profile?.Source,
            [.. (profile?.Rates ?? []).Select(r => new EffectiveTaxRateDto(r.RateId, r.Name, r.Type, r.Rate, r.IsCompound, r.FiscalCode, r.Sequence))]);
    }
}
