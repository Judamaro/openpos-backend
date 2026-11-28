// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Settings;

/// <summary>Handler of <see cref="GetBusinessSettingsQuery"/>.</summary>
/// <param name="repository">Business settings repository.</param>
internal sealed class GetBusinessSettingsQueryHandler(IBusinessSettingsRepository repository) : IQueryHandler<GetBusinessSettingsQuery, BusinessSettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<BusinessSettingsDto>> Handle(GetBusinessSettingsQuery query, CancellationToken cancellationToken) =>
        await repository.GetAsync(cancellationToken) is { } settings
            ? BusinessSettingsDto.From(settings)
            : BusinessSettingsErrors.NotFound();
}

/// <summary>Handler of <see cref="UpdateBusinessSettingsCommand"/>.</summary>
/// <param name="repository">Business settings repository.</param>
/// <param name="currencies">Currency reference data.</param>
/// <param name="taxIdValidators">Registered tax id validators.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class UpdateBusinessSettingsCommandHandler(
    IBusinessSettingsRepository repository,
    ICurrencyRepository currencies,
    IEnumerable<ITaxIdValidator> taxIdValidators,
    IOrganizationUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<UpdateBusinessSettingsCommand, BusinessSettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<BusinessSettingsDto>> Handle(UpdateBusinessSettingsCommand command, CancellationToken cancellationToken)
    {
        var settings = await repository.GetAsync(cancellationToken);
        if (settings is null)
        {
            return BusinessSettingsErrors.NotFound();
        }

        var versionCheck = settings.EnsureVersion(command.ExpectedVersion);
        if (versionCheck.IsFailure)
        {
            return versionCheck.Error;
        }

        var patch = command.Patch;
        if (patch.BaseCurrency is not null && !await currencies.ExistsAsync(patch.BaseCurrency.Trim().ToUpperInvariant(), cancellationToken))
        {
            return CurrencyErrors.NotIso4217("base_currency");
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
                    Before: changes.Value.ToDictionary(change => change.Field, change => change.Old),
                    After: changes.Value.ToDictionary(change => change.Field, change => change.New)),
                cancellationToken);
            await events.PublishAsync(new BusinessSettingsUpdated(settings.Id, changes.Value), cancellationToken: cancellationToken);
        }

        return BusinessSettingsDto.From(settings);
    }
}

/// <summary>Handler of <see cref="UploadLogoCommand"/>.</summary>
/// <param name="repository">Business settings repository.</param>
/// <param name="processor">Validates and converts the logo.</param>
/// <param name="assets">Asset storage.</param>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
internal sealed class UploadLogoCommandHandler(
    IBusinessSettingsRepository repository,
    ILogoProcessor processor,
    IAssetStore assets,
    IOrganizationUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) : ICommandHandler<UploadLogoCommand, LogoDto>
{
    /// <summary>Maximum size of the uploaded logo in bytes.</summary>
    public const int MaxLogoBytes = 1024 * 1024;

    /// <inheritdoc />
    public async Task<Result<LogoDto>> Handle(UploadLogoCommand command, CancellationToken cancellationToken)
    {
        if (command.Content.Length > MaxLogoBytes)
        {
            return BusinessSettingsErrors.LogoTooLarge();
        }

        var settings = await repository.GetAsync(cancellationToken);
        if (settings is null)
        {
            return BusinessSettingsErrors.NotFound();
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
                Before: changes.ToDictionary(change => change.Field, change => change.Old),
                After: changes.ToDictionary(change => change.Field, change => change.New)),
            cancellationToken);
        await events.PublishAsync(new BusinessSettingsUpdated(settings.Id, changes), cancellationToken: cancellationToken);
        return new LogoDto(original.Id, mono?.Id, processed.Value.ContentType, processed.Value.MonochromeWidth, settings.Version);
    }
}

/// <summary>Handler of <see cref="ListCurrenciesQuery"/>.</summary>
/// <param name="catalog">Currency catalog.</param>
internal sealed class ListCurrenciesQueryHandler(ICurrencyCatalog catalog) : IQueryHandler<ListCurrenciesQuery, IReadOnlyList<CurrencyInfo>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<CurrencyInfo>>> Handle(ListCurrenciesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<CurrencyInfo>>.Success(await catalog.ListAsync(cancellationToken));
}

/// <summary>Handler of <see cref="GetDenominationsQuery"/>.</summary>
/// <param name="catalog">Currency catalog.</param>
internal sealed class GetDenominationsQueryHandler(ICurrencyCatalog catalog) : IQueryHandler<GetDenominationsQuery, IReadOnlyList<DenominationInfo>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DenominationInfo>>> Handle(GetDenominationsQuery query, CancellationToken cancellationToken)
    {
        var code = query.CurrencyCode.Trim().ToUpperInvariant();
        if (await catalog.FindAsync(code, cancellationToken) is null)
        {
            return CurrencyErrors.NotFound(code);
        }

        return Result<IReadOnlyList<DenominationInfo>>.Success(await catalog.GetDenominationsAsync(code, cancellationToken));
    }
}
