// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>
/// Extension point of POS-06 RN-5 (Fase 3): a fiscal plugin issues the credit note of an electronic document before the sale is voided. The MVP
/// registers a no-op, so the <c>VOID_PENDING_FISCAL</c> path (the plugin fails, the sale waits in that state and the API answers
/// <c>FISCAL_VOID_PENDING</c> 202) is documented but not reachable.
/// </summary>
public interface IFiscalVoidHook
{
    /// <summary>Called inside the void transaction, before anything is reversed. A failure aborts the void.</summary>
    /// <param name="context">The sale being voided.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success to go on, or the error that stops the void.</returns>
    Task<Result> BeforeVoidAsync(FiscalVoidContext context, CancellationToken cancellationToken);
}
