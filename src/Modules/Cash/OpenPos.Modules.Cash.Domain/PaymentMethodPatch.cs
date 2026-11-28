// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Fields of a payment method that a PATCH may change. <c>null</c> (or an unset <see cref="Patchable{T}"/>) leaves the value as it is.</summary>
/// <param name="Name">The new name.</param>
/// <param name="Kind">The new kind.</param>
/// <param name="RequiresReference">Whether a payment needs a reference.</param>
/// <param name="OpensDrawer">Whether the drawer opens for the method.</param>
/// <param name="PluginProvider">The plugin that processes the payment.</param>
/// <param name="SortOrder">The position in the list.</param>
/// <param name="Status">The new status.</param>
/// <param name="BranchIds">The branches where the method is offered.</param>
public sealed record PaymentMethodPatch(
    string? Name = null,
    PaymentKind? Kind = null,
    bool? RequiresReference = null,
    bool? OpensDrawer = null,
    Patchable<string?> PluginProvider = default,
    int? SortOrder = null,
    PaymentMethodStatus? Status = null,
    Patchable<IReadOnlyList<Guid>?> BranchIds = default);
