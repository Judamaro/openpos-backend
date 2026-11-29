// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>The nullable discount kind converter.</summary>
internal sealed class NullableDiscountKindConverter() : ValueConverter<DiscountKind?, string?>(
    kind => kind == null ? null : kind.ToString()!.ToUpperInvariant(),
    text => text == null ? null : Enum.Parse<DiscountKind>(text, true));
