// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Contracts;

/// <summary>What happened when a hook was invoked.</summary>
public enum HookStatus
{
    /// <summary>The plugin answered with a 2xx.</summary>
    Succeeded,

    /// <summary>No ACTIVE plugin implements the contract (or the operation): the core operation continues as if there were no provider.</summary>
    NoProvider,

    /// <summary>The plugin did not answer in time (non-blocking operation: only logged).</summary>
    TimedOut,

    /// <summary>The plugin answered with an error or could not be reached (non-blocking operation: only logged).</summary>
    Failed,
}

/// <summary>The outcome of a hook call that did not fail the core operation.</summary>
/// <param name="Status">What happened.</param>
/// <param name="PluginId">The plugin that was called, or null when there is no provider.</param>
/// <param name="LatencyMs">Milliseconds the call took (0 without a provider).</param>
/// <param name="StatusCode">HTTP status of the answer, if there was one.</param>
/// <param name="ResponseJson">The body of the answer (JSON when the plugin sent JSON, otherwise its text), if any.</param>
/// <param name="Error">What went wrong, for a timeout or a failure.</param>
public sealed record HookResult(HookStatus Status, string? PluginId, int LatencyMs, int? StatusCode, string? ResponseJson, string? Error)
{
    /// <summary>Gets the result of a call nobody answered because no plugin implements the contract.</summary>
    public static HookResult NoProvider { get; } = new(HookStatus.NoProvider, null, 0, null, null, null);
}

/// <summary>Calls the hooks of the plugins (API-03 RN-8): <c>POST {base_url}/pos/hooks/{contract}/{operation}</c>, signed like a webhook, 3 s timeout.</summary>
public interface IPluginHookInvoker
{
    /// <summary>
    /// Invokes an operation of a contract on the ACTIVE plugin that implements it. When the operation is declared <c>blocking</c> in the manifest, a
    /// timeout fails the call with PLUGIN_HOOK_TIMEOUT (504) and any other failure with PROVIDER_UNAVAILABLE (503), so the core operation fails
    /// too; five blocking timeouts in a row put the plugin in ERROR. A non-blocking failure is logged and returned as a <see cref="HookResult"/>.
    /// </summary>
    /// <param name="contract">The contract (<c>Diagnostics</c>, later <c>PaymentProvider</c>...).</param>
    /// <param name="operation">The operation (<c>ping</c>).</param>
    /// <param name="payloadJson">The JSON payload sent to the plugin, or null for <c>{}</c>.</param>
    /// <param name="pluginId">Restricts the call to one plugin, or null for the first ACTIVE one that implements the contract.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The outcome, or the error of a failed blocking operation.</returns>
    Task<Result<HookResult>> InvokeAsync(string contract, string operation, string? payloadJson = null, string? pluginId = null, CancellationToken cancellationToken = default);
}
