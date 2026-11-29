// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>A customer that already uses a unique value: <paramref name="Field"/> is <c>document</c>, <c>phone</c> or <c>email</c>.</summary>
/// <param name="ExistingId">The customer that holds the value.</param>
/// <param name="Field">Which unique value collides: <c>document</c>, <c>phone</c> or <c>email</c>.</param>
public sealed record CustomerDuplicate(Guid ExistingId, string Field);
