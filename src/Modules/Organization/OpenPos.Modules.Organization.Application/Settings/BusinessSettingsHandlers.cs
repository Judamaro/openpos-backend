// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Events;
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Organization.Application.Abstractions;
using OpenPos.Modules.Organization.Contracts.Events;
using OpenPos.Modules.Organization.Application.Services;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Organization.Domain;
using OpenPos.Modules.Platform.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Organization.Application.Settings;

public sealed record GetBusinessSettingsQuery : IQuery<BusinessSettingsDto>;

internal sealed class GetBusinessSettingsQueryHandler(IBusinessSettingsRepository repository) : IQueryHandler<GetBusinessSettingsQuery, BusinessSettingsDto>
{
    public async Task<Result<BusinessSettingsDto>> Handle(GetBusinessSettingsQuery query, CancellationToken cancellationToken) =>
        await repository.GetAsync(cancellationToken) is { } settings
            ? BusinessSettingsDto.From(settings)
            : Error.NotFound("The business settings do not exist yet");
}

/// <summary>PATCH of the business settings guarded by <c>If-Match</c> (spec CFG-01).</summary>
public sealed record UpdateBusinessSettingsCommand(int ExpectedVersion, BusinessSettingsPatch Patch) : ICommand<BusinessSettingsDto>;

public sealed class UpdateBusinessSettingsCommandValidator : AbstractValidator<UpdateBusinessSettingsCommand>
{
    public UpdateBusinessSettingsCommandValidator() =>
        RuleFor(c => c.Patch).NotNull();
}

internal sealed class UpdateBusinessSettingsCommandHandler(
    IBusinessSettingsRepository repository,
    ICurrencyRepository currencies,
    IEnumerable<ITaxIdValidator> taxIdValidators,
    IOrganizationUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<UpdateBusinessSettingsCommand, BusinessSettingsDto>
{
    public async Task<Result<BusinessSettingsDto>> Handle(UpdateBusinessSettingsCommand command, CancellationToken cancellationToken)
    {
        var settings = await repository.GetAsync(cancellationToken);
        if (settings is null)
        {
            return Error.NotFound("The business settings do not exist yet");
        }

        var versionCheck = settings.EnsureVersion(command.ExpectedVersion);
        if (versionCheck.IsFailure)
        {
            return versionCheck.Error;
        }

        var patch = command.Patch;
        if (patch.BaseCurrency is not null && !await currencies.ExistsAsync(patch.BaseCurrency.Trim().ToUpperInvariant(), cancellationToken))
        {
            return Error.Validation("base_currency", "is not an ISO 4217 currency", "unknown_currency");
        }

        if (patch.TaxId is not null || patch.CountryCode is not null)
        {
            var country = (patch.CountryCode ?? settings.CountryCode).Trim().ToUpperInvariant();
            var taxId = patch.TaxId ?? settings.TaxId;
            var normalized = TaxIdValidation.Validate(taxIdValidators, country, taxId);
            if (normalized.IsFailure)
            {
                return normalized.Error;
            }

            patch = patch with { TaxId = normalized.Value };
        }

        var changes = settings.Update(patch);
        if (changes.IsFailure)
        {
            return changes.Error;
        }

        if (changes.Value.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "settings.business.updated",
                    "business_settings",
                    settings.Id.ToString(),
                    Before: changes.Value.ToDictionary(c => c.Field, c => c.Old),
                    After: changes.Value.ToDictionary(c => c.Field, c => c.New)),
                cancellationToken);
            await events.PublishAsync(new BusinessSettingsUpdated(settings.Id, changes.Value), cancellationToken: cancellationToken);
        }

        return BusinessSettingsDto.From(settings);
    }
}

/// <summary>PUT of the business logo (PNG, JPG or SVG up to 1 MB).</summary>
public sealed record UploadLogoCommand(byte[] Content) : ICommand<LogoDto>;

internal sealed class UploadLogoCommandHandler(
    IBusinessSettingsRepository repository,
    ILogoProcessor processor,
    IAssetStore assets,
    IOrganizationUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<UploadLogoCommand, LogoDto>
{
    public const int MaxLogoBytes = 1024 * 1024;

    public async Task<Result<LogoDto>> Handle(UploadLogoCommand command, CancellationToken cancellationToken)
    {
        if (command.Content.Length > MaxLogoBytes)
        {
            return Error.From(ErrorCodes.LogoTooLarge, detail: "The logo must not exceed 1 MB");
        }

        var settings = await repository.GetAsync(cancellationToken);
        if (settings is null)
        {
            return Error.NotFound("The business settings do not exist yet");
        }

        var processed = processor.Process(command.Content);
        if (processed.IsFailure)
        {
            return processed.Error;
        }

        var original = await assets.SaveAsync(command.Content, processed.Value.ContentType, cancellationToken);
        StoredAsset? mono = processed.Value.MonochromePng is { } png
            ? await assets.SaveAsync(png, "image/png", cancellationToken)
            : null;

        var before = (settings.LogoAssetId, settings.LogoMonoAssetId);
        var previous = settings.ChangeLogo(original.Id, mono?.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        foreach (var obsolete in new[] { previous.Logo, previous.LogoMono }.Where(id => id is not null))
        {
            await assets.DeleteAsync(obsolete!.Value, cancellationToken);
        }

        var changes = new List<FieldChange>
        {
            new("logo_asset_id", before.LogoAssetId, original.Id),
            new("logo_mono_asset_id", before.LogoMonoAssetId, mono?.Id),
        };
        await audit.RecordAsync(
            new AuditEntry(
                "settings.business.logo_updated",
                "business_settings",
                settings.Id.ToString(),
                Before: changes.ToDictionary(c => c.Field, c => c.Old),
                After: changes.ToDictionary(c => c.Field, c => c.New)),
            cancellationToken);
        await events.PublishAsync(new BusinessSettingsUpdated(settings.Id, changes), cancellationToken: cancellationToken);

        return new LogoDto(original.Id, mono?.Id, processed.Value.ContentType, processed.Value.MonochromeWidth, settings.Version);
    }
}

public sealed record ListCurrenciesQuery : IQuery<IReadOnlyList<CurrencyInfo>>;

internal sealed class ListCurrenciesQueryHandler(ICurrencyCatalog catalog) : IQueryHandler<ListCurrenciesQuery, IReadOnlyList<CurrencyInfo>>
{
    public async Task<Result<IReadOnlyList<CurrencyInfo>>> Handle(ListCurrenciesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<CurrencyInfo>>.Success(await catalog.ListAsync(cancellationToken));
}

public sealed record GetDenominationsQuery(string CurrencyCode) : IQuery<IReadOnlyList<DenominationInfo>>;

internal sealed class GetDenominationsQueryHandler(ICurrencyCatalog catalog) : IQueryHandler<GetDenominationsQuery, IReadOnlyList<DenominationInfo>>
{
    public async Task<Result<IReadOnlyList<DenominationInfo>>> Handle(GetDenominationsQuery query, CancellationToken cancellationToken)
    {
        var code = query.CurrencyCode.Trim().ToUpperInvariant();
        if (await catalog.FindAsync(code, cancellationToken) is null)
        {
            return Error.NotFound($"Unknown currency {code}");
        }

        return Result<IReadOnlyList<DenominationInfo>>.Success(await catalog.GetDenominationsAsync(code, cancellationToken));
    }
}
