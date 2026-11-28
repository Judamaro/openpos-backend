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

    /// <summary>The void reasons sql (POS-06).</summary>
    public const string VoidReasonsSql =
        """
        INSERT INTO sales.void_reasons (code, name, status, sort_order) VALUES
            ('TYPING_ERROR', 'Error de digitación', 'ACTIVE', 1),
            ('CUSTOMER_REGRET', 'Cliente desiste de la compra', 'ACTIVE', 2),
            ('WRONG_PAYMENT', 'Error en el pago', 'ACTIVE', 3),
            ('OTHER', 'Otro', 'ACTIVE', 4)
        ON CONFLICT (code) DO NOTHING;
        """;

    /// <summary>The default print templates sql (RECEIPT, Z_REPORT and CASH_MOVEMENT for 58 and 80 mm), idempotent.</summary>
    public static string PrintTemplatesSql =>
        string.Concat(
            DefaultTemplates.All.Select(template =>
                $"INSERT INTO sales.print_templates (id, type, name, body, is_default, paper_width, register_id, created_at, updated_at, version) VALUES ('{template.Id}', '{template.Type}', '{template.Name}', $tpl${template.Body}$tpl$, true, {template.Width}, NULL, now(), now(), 1) ON CONFLICT (id) DO NOTHING;\n"));
}
