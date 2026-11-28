// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Sales.Infrastructure.Persistence;

/// <summary>Reference data of the module (idempotent SQL): the discount reasons of POS-03 RN-5.</summary>
internal static class SalesSeed
{
    /// <summary>The discount reasons sql.</summary>
    public const string DiscountReasonsSql =
        """
        INSERT INTO sales.discount_reasons (code, name, status, sort_order) VALUES
            ('CUSTOMER_LOYALTY', 'Cliente frecuente', 'ACTIVE', 1),
            ('DAMAGED_ITEM', 'Producto averiado', 'ACTIVE', 2),
            ('PROMOTION', 'Promoción', 'ACTIVE', 3),
            ('MANAGER_COURTESY', 'Cortesía de la gerencia', 'ACTIVE', 4),
            ('OTHER', 'Otro', 'ACTIVE', 5)
        ON CONFLICT (code) DO NOTHING;
        """;
}
