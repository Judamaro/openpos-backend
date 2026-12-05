// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>The default print templates (RECEIPT, Z_REPORT and CASH_MOVEMENT for 58 and 80 mm) seeded by the migration and re-seeded in tests.</summary>
internal static class DefaultTemplates
{
    private const string ReceiptHead =
        """
        {{{logo}}}
        {{#center}}{{#bold}}{{business.legal_name}}{{/bold}}{{/center}}
        {{#business.has_trade_name}}
        {{#center}}{{business.trade_name}}{{/center}}
        {{/business.has_trade_name}}
        {{#center}}NIT {{business.tax_id}}{{/center}}
        {{#business.has_address}}
        {{#center}}{{business.address}} {{business.city}}{{/center}}
        {{/business.has_address}}
        {{rule}}
        {{#cols}}Ticket|{{ticket_number}}{{/cols}}
        {{#cols}}Fecha|{{issued_at}}{{/cols}}
        {{#cols}}Cajero|{{cashier}}{{/cols}}
        {{#cols}}Caja|{{register}}{{/cols}}
        {{#has_customer}}
        Cliente: {{customer.name}}
        {{customer.document}}
        {{/has_customer}}
        {{#is_voided}}
        {{#center}}{{#big}}{{void_legend}}{{/big}}{{/center}}
        {{/is_voided}}
        {{#is_copy}}
        {{#center}}{{#bold}}COPIA No. {{reprint_number}} - {{reprinted_at}}{{/bold}}{{/center}}
        {{/is_copy}}
        {{rule}}

        """;

    private const string Lines80 =
        """
        {{#lines}}
        {{#is_modifier}}
        {{#has_amount}}
        {{#cols}}  + {{name}}|{{total}}{{/cols}}
        {{/has_amount}}
        {{^has_amount}}
          + {{name}}
        {{/has_amount}}
        {{/is_modifier}}
        {{^is_modifier}}
        {{name}}
        {{#cols}}  {{quantity}} x {{unit_price}}|{{total}}{{/cols}}
        {{#has_discount}}
        {{#cols}}  Descuento|-{{discount}}{{/cols}}
        {{/has_discount}}
        {{/is_modifier}}
        {{/lines}}
        {{rule}}
        {{#cols}}Subtotal|{{subtotal}}{{/cols}}
        {{#has_discounts}}
        {{#cols}}Descuentos|-{{discount_total}}{{/cols}}
        {{/has_discounts}}
        {{#taxes}}
        {{#cols}}{{name}} {{rate}} (base {{base}})|{{amount}}{{/cols}}
        {{/taxes}}
        {{#has_rounding}}
        {{#cols}}Redondeo|{{rounding_adjustment}}{{/cols}}
        {{/has_rounding}}
        {{#bold}}{{#cols}}TOTAL|{{symbol}}{{total}}{{/cols}}{{/bold}}
        {{rule}}
        {{#payments}}
        {{#cols}}{{method}}|{{amount}}{{/cols}}
        {{#has_reference}}
          Ref: {{reference}}
        {{/has_reference}}
        {{/payments}}
        {{#has_change}}
        {{#cols}}Cambio|{{change_total}}{{/cols}}
        {{/has_change}}
        {{#has_credit_balance}}
        {{#cols}}Saldo pendiente|{{credit_balance}}{{/cols}}
        {{/has_credit_balance}}
        {{#has_layaway}}
        {{#center}}{{#bold}}SEPARADO{{/bold}}{{/center}}
        {{#cols}}Total|{{layaway_total}}{{/cols}}
        {{#cols}}Abonado|{{layaway_paid}}{{/cols}}
        {{#bold}}{{#cols}}Saldo|{{layaway_balance}}{{/cols}}{{/bold}}
        {{#cols}}Vence|{{layaway_expires}}{{/cols}}
        {{/has_layaway}}
        {{#has_loyalty}}
        {{#cols}}Puntos ganados|{{loyalty_earned}}{{/cols}}
        {{#cols}}Saldo de puntos|{{loyalty_balance}}{{/cols}}
        {{/has_loyalty}}
        {{rule}}
        {{#center}}Gracias por su compra!{{/center}}
        {{#qr}}{{qr_content}}{{/qr}}
        {{drawer}}{{cut}}
        """;

    private const string Lines58 =
        """
        {{#lines}}
        {{#is_modifier}}
        {{#has_amount}}
        {{#cols}}  + {{name}}|{{total}}{{/cols}}
        {{/has_amount}}
        {{^has_amount}}
          + {{name}}
        {{/has_amount}}
        {{/is_modifier}}
        {{^is_modifier}}
        {{name}}
        {{#cols}}{{quantity}} x {{unit_price}}|{{total}}{{/cols}}
        {{#has_discount}}
        {{#cols}}Desc.|-{{discount}}{{/cols}}
        {{/has_discount}}
        {{/is_modifier}}
        {{/lines}}
        {{rule}}
        {{#cols}}Subtotal|{{subtotal}}{{/cols}}
        {{#taxes}}
        {{#cols}}{{name}} {{rate}}|{{amount}}{{/cols}}
        {{/taxes}}
        {{#has_rounding}}
        {{#cols}}Redondeo|{{rounding_adjustment}}{{/cols}}
        {{/has_rounding}}
        {{#bold}}{{#cols}}TOTAL|{{symbol}}{{total}}{{/cols}}{{/bold}}
        {{rule}}
        {{#payments}}
        {{#cols}}{{method}}|{{amount}}{{/cols}}
        {{#has_reference}}
        Ref: {{reference}}
        {{/has_reference}}
        {{/payments}}
        {{#has_change}}
        {{#cols}}Cambio|{{change_total}}{{/cols}}
        {{/has_change}}
        {{#has_credit_balance}}
        {{#cols}}Saldo pendiente|{{credit_balance}}{{/cols}}
        {{/has_credit_balance}}
        {{#has_layaway}}
        {{#center}}{{#bold}}SEPARADO{{/bold}}{{/center}}
        {{#cols}}Total|{{layaway_total}}{{/cols}}
        {{#cols}}Abonado|{{layaway_paid}}{{/cols}}
        {{#bold}}{{#cols}}Saldo|{{layaway_balance}}{{/cols}}{{/bold}}
        {{#cols}}Vence|{{layaway_expires}}{{/cols}}
        {{/has_layaway}}
        {{#has_loyalty}}
        {{#cols}}Puntos ganados|{{loyalty_earned}}{{/cols}}
        {{#cols}}Saldo de puntos|{{loyalty_balance}}{{/cols}}
        {{/has_loyalty}}
        {{rule}}
        {{#center}}Gracias por su compra!{{/center}}
        {{#qr}}{{qr_content}}{{/qr}}
        {{drawer}}{{cut}}
        """;

    private const string Z =
        """
        {{#center}}{{#bold}}REPORTE Z{{/bold}}{{/center}}
        {{#center}}{{business.legal_name}}{{/center}}
        {{#center}}NIT {{business.tax_id}}{{/center}}
        {{rule}}
        {{#cols}}Caja|{{session.register}}{{/cols}}
        {{#cols}}Sesion|{{session.number}}{{/cols}}
        {{#cols}}Apertura|{{session.opened_at}}{{/cols}}
        {{#cols}}Cierre|{{session.closed_at}}{{/cols}}
        {{#cols}}Cajero|{{session.opened_by}}{{/cols}}
        {{rule}}
        {{#cols}}Ventas|{{sales.count}}{{/cols}}
        {{#cols}}Total ventas|{{symbol}}{{sales.gross}}{{/cols}}
        {{#cols}}Descuentos|{{sales.discounts}}{{/cols}}
        {{#cols}}Anulaciones|{{sales.voids_count}} / {{sales.voids_amount}}{{/cols}}
        {{#cols}}Tickets|{{sales.first_ticket}} - {{sales.last_ticket}}{{/cols}}
        {{#taxes}}
        {{#cols}}{{name}} {{rate}}|{{amount}}{{/cols}}
        {{/taxes}}
        {{rule}}
        {{#methods}}
        {{#cols}}{{name}}|{{expected}}{{/cols}}
        {{/methods}}
        {{rule}}
        {{#cols}}Fondo|{{cash.opening_float}}{{/cols}}
        {{#cols}}Ventas efectivo|{{cash.cash_sales}}{{/cols}}
        {{#cols}}Ingresos|{{cash.movements_in}}{{/cols}}
        {{#cols}}Retiros|{{cash.movements_out}}{{/cols}}
        {{#cols}}Esperado|{{cash.expected}}{{/cols}}
        {{#cols}}Contado|{{cash.counted}}{{/cols}}
        {{#bold}}{{#cols}}Diferencia|{{cash.difference}}{{/cols}}{{/bold}}
        {{rule}}
        {{cut}}
        """;

    private const string CashMovement =
        """
        {{#center}}{{#bold}}{{type_label}} DE EFECTIVO{{/bold}}{{/center}}
        {{#center}}{{business.legal_name}}{{/center}}
        {{rule}}
        {{#cols}}Numero|{{number}}{{/cols}}
        {{#cols}}Fecha|{{created_at}}{{/cols}}
        {{#cols}}Caja|{{register}}{{/cols}}
        {{#cols}}Cajero|{{cashier}}{{/cols}}
        {{#cols}}Motivo|{{reason}}{{/cols}}
        {{note}}
        {{#bold}}{{#cols}}VALOR|{{symbol}}{{amount}}{{/cols}}{{/bold}}
        {{rule}}
        Firma:
        {{cut}}
        """;

    /// <summary>The seeded templates: (id, type, name, width, body).</summary>
    public static IReadOnlyList<(Guid Id, string Type, string Name, int Width, string Body)> All { get; } =
    [
        (Guid.Parse("0193a000-0000-7000-8000-000000000a58"), "RECEIPT", "Ticket 58 mm", 58, ReceiptHead + Lines58),
        (Guid.Parse("0193a000-0000-7000-8000-000000000a80"), "RECEIPT", "Ticket 80 mm", 80, ReceiptHead + Lines80),
        (Guid.Parse("0193a000-0000-7000-8000-000000000b58"), "Z_REPORT", "Reporte Z 58 mm", 58, Z),
        (Guid.Parse("0193a000-0000-7000-8000-000000000b80"), "Z_REPORT", "Reporte Z 80 mm", 80, Z),
        (Guid.Parse("0193a000-0000-7000-8000-000000000c58"), "CASH_MOVEMENT", "Comprobante de caja 58 mm", 58, CashMovement),
        (Guid.Parse("0193a000-0000-7000-8000-000000000c80"), "CASH_MOVEMENT", "Comprobante de caja 80 mm", 80, CashMovement),
    ];
}
