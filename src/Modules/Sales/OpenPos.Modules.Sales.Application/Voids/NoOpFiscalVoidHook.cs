// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>The MVP hook: no fiscal document exists, so there is nothing to cancel.</summary>
internal sealed class NoOpFiscalVoidHook : IFiscalVoidHook
{
    /// <inheritdoc />
    public Task<Result> BeforeVoidAsync(FiscalVoidContext context, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
}
