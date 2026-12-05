// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>Handlers of the registry sources (API-03 RN-1).</summary>
/// <param name="sources">Registry source repository.</param>
/// <param name="plugins">Plugin repository.</param>
/// <param name="urlValidator">Checks the URL of the index.</param>
/// <param name="audit">The audit log.</param>
internal sealed class RegistrySourceHandlers(IPluginRegistrySourceRepository sources, IPluginRepository plugins, IWebhookUrlValidator urlValidator, IAuditLog audit) :
    IQueryHandler<ListRegistrySourcesQuery, IReadOnlyList<PluginRegistrySourceDto>>,
    IQueryHandler<GetRegistrySourceQuery, PluginRegistrySourceDto>,
    ICommandHandler<CreateRegistrySourceCommand, PluginRegistrySourceDto>,
    ICommandHandler<DeleteRegistrySourceCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<PluginRegistrySourceDto>>> Handle(ListRegistrySourcesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PluginRegistrySourceDto>>.Success([.. (await sources.ListAsync(cancellationToken)).Select(PluginRegistrySourceDto.From)]);

    /// <inheritdoc />
    public async Task<Result<PluginRegistrySourceDto>> Handle(GetRegistrySourceQuery query, CancellationToken cancellationToken) =>
        await sources.GetAsync(query.Id, cancellationToken) is { } source ? PluginRegistrySourceDto.From(source) : PluginErrors.SourceNotFound();

    /// <inheritdoc />
    public async Task<Result<PluginRegistrySourceDto>> Handle(CreateRegistrySourceCommand command, CancellationToken cancellationToken)
    {
        var created = PluginRegistrySource.Create(Guid.CreateVersion7(), command.Name, command.Url, command.TrustedKeys, command.Enabled ?? true);
        if (created.IsFailure)
        {
            return created.Error;
        }

        if ((await sources.ListAsync(cancellationToken)).Count >= PluginLimits.MaxSources)
        {
            return Error.Validation("sources", $"at most {PluginLimits.MaxSources} registry sources are allowed", "limit_exceeded");
        }

        var url = await urlValidator.ValidateAsync(created.Value.Url, cancellationToken);
        if (url.IsFailure)
        {
            var reason = url.Error.Errors?.FirstOrDefault()?.Message ?? "is not acceptable";
            return Error.Validation("url", reason, "invalid");
        }

        sources.Add(created.Value);
        await sources.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("integrations.plugin_source.created", "plugin_registry_source", created.Value.Id.ToString(), After: new { name = created.Value.Name, url = created.Value.Url, trusted_keys = created.Value.TrustedKeys.Length, enabled = created.Value.Enabled }),
            cancellationToken);
        return PluginRegistrySourceDto.From(created.Value);
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> Handle(DeleteRegistrySourceCommand command, CancellationToken cancellationToken)
    {
        var source = await sources.GetAsync(command.Id, cancellationToken);
        if (source is null)
        {
            return PluginErrors.SourceNotFound();
        }

        if (await plugins.AnyInstalledFromAsync(source.Id, cancellationToken))
        {
            return PluginErrors.SourceInUse();
        }

        sources.Remove(source);
        await sources.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("integrations.plugin_source.deleted", "plugin_registry_source", source.Id.ToString(), Before: new { name = source.Name, url = source.Url }), cancellationToken);
        return Unit.Value;
    }
}
