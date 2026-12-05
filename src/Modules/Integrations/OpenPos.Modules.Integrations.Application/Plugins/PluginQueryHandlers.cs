// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>Read side of the plugins: the list, one plugin, the registry and the ping (API-03).</summary>
/// <param name="plugins">Plugin repository.</param>
/// <param name="sources">Registry source repository.</param>
/// <param name="registry">Reads the registry indexes.</param>
/// <param name="hooks">Calls the hooks of the plugins.</param>
internal sealed class PluginQueryHandlers(IPluginRepository plugins, IPluginRegistrySourceRepository sources, IPluginRegistryClient registry, IPluginHookInvoker hooks) :
    IQueryHandler<ListPluginsQuery, IReadOnlyList<PluginDto>>,
    IQueryHandler<GetPluginQuery, PluginDto>,
    IQueryHandler<ListRegistryQuery, RegistryListDto>,
    IQueryHandler<PingPluginQuery, PluginPingDto>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<PluginDto>>> Handle(ListPluginsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PluginDto>>.Success([.. (await plugins.ListAsync(cancellationToken)).Select(PluginDto.From)]);

    /// <inheritdoc />
    public async Task<Result<PluginDto>> Handle(GetPluginQuery query, CancellationToken cancellationToken) =>
        await plugins.GetAsync(query.Id, cancellationToken) is { } plugin ? PluginDto.From(plugin) : PluginErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<RegistryListDto>> Handle(ListRegistryQuery query, CancellationToken cancellationToken)
    {
        var installed = (await plugins.ListAsync(cancellationToken)).Where(plugin => plugin.IsInstalled).ToDictionary(plugin => plugin.Id, plugin => plugin.PluginVersion, StringComparer.Ordinal);
        var text = string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim();
        var data = new List<RegistryPluginDto>();
        var unavailable = new List<string>();
        foreach (var source in (await sources.ListAsync(cancellationToken)).Where(source => source.Enabled))
        {
            var index = await registry.GetIndexAsync(source, cancellationToken);
            if (index.IsFailure)
            {
                unavailable.Add(source.Name);
                continue;
            }

            foreach (var plugin in index.Value)
            {
                if (text is not null
                    && !plugin.Id.Contains(text, StringComparison.OrdinalIgnoreCase)
                    && !plugin.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                    && plugin.Description?.Contains(text, StringComparison.OrdinalIgnoreCase) != true)
                {
                    continue;
                }

                var versions = plugin.Versions.Select(version => new RegistryVersionDto(version.Version, version.CoreCompat, IsCompatible(version.CoreCompat))).ToList();
                data.Add(new RegistryPluginDto(source.Id, source.Name, plugin.Id, plugin.Name, plugin.Description, installed.GetValueOrDefault(plugin.Id), versions));
            }
        }

        return new RegistryListDto(data, unavailable);
    }

    /// <inheritdoc />
    public async Task<Result<PluginPingDto>> Handle(PingPluginQuery query, CancellationToken cancellationToken)
    {
        var plugin = await plugins.GetAsync(query.Id, cancellationToken);
        if (plugin is null)
        {
            return PluginErrors.NotFound();
        }

        if (plugin.Status != PluginStatus.Active)
        {
            return PluginErrors.InvalidState("The plugin is not ACTIVE");
        }

        var called = await hooks.InvokeAsync(PluginLimits.DiagnosticsContract, PluginLimits.PingOperation, "{}", plugin.Id, cancellationToken);
        if (called.IsFailure)
        {
            return called.Error;
        }

        var result = called.Value;
        JsonElement? response = null;
        if (result.ResponseJson is { } json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                response = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                using var document = JsonDocument.Parse(JsonSerializer.Serialize(json));
                response = document.RootElement.Clone();
            }
        }

        var status = result.Status switch
        {
            HookStatus.Succeeded => "OK",
            HookStatus.TimedOut => "TIMEOUT",
            HookStatus.NoProvider => "NO_PROVIDER",
            _ => "FAILED",
        };
        return new PluginPingDto(plugin.Id, status, result.LatencyMs, result.StatusCode, response, result.Error);
    }

    private static bool IsCompatible(string range) =>
        VersionRange.TryParse(range, out var parsed) && VersionRange.IsCompatibleWithCore(parsed, AppVersion.Version);
}
