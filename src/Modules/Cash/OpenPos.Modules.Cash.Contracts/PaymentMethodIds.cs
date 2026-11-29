// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Well-known ids of the payment methods seeded by the Cash migration (they are ordinary rows and may be edited).</summary>
public static class PaymentMethodIds
{
    /// <summary><c>cash</c>: Efectivo (CASH, opens the drawer).</summary>
    public static readonly Guid Cash = new("01930000-0000-7000-8000-00000000ca01");

    /// <summary><c>card</c>: Tarjeta datafono (CARD, requires a reference).</summary>
    public static readonly Guid Card = new("01930000-0000-7000-8000-00000000ca02");

    /// <summary><c>transfer</c>: Transferencia (TRANSFER, requires a reference).</summary>
    public static readonly Guid Transfer = new("01930000-0000-7000-8000-00000000ca03");
}
