// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>Outcome of a stats verification.</summary>
/// <param name="CustomersChecked">Customers that have purchases or stored stats.</param>
/// <param name="Drifted">Customers whose stored figures differ from the recomputed ones.</param>
/// <param name="Repaired">Whether the stored rows were replaced.</param>
public sealed record CustomerStatsVerification(int CustomersChecked, int Drifted, bool Repaired);
