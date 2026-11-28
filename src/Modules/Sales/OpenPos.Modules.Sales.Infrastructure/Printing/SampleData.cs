// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Sample data to preview any template type and to snapshot-test the default ones.</summary>
internal static class SampleData
{
    /// <summary>A sample sale: mixed payment, taxes, a discount, accents and a customer.</summary>
    /// <returns>The receipt.</returns>
    public static ReceiptDocument Receipt() =>
        new(
            Guid.Parse("0193a2aa-0000-7000-8000-000000000001"),
            "A-1024",
            "COMPLETED",
            false,
            null,
            false,
            null,
            null,
            new ReceiptBusiness("Tienda de Prueba SAS", "La Tienda de la Esquina", "800197268-4", "Calle 10 # 5-20", "Bogotá", null),
            "Sucursal Principal",
            "Caja 1",
            "María Peña",
            new ReceiptCustomer(Guid.Parse("0193a2aa-0000-7000-8000-000000000002"), "José Núñez", "CC", "1020304050"),
            new DateTimeOffset(2026, 11, 28, 15, 30, 0, TimeSpan.Zero),
            "America/Bogota",
            "es-CO",
            "COP",
            "$",
            0,
            [
                new ReceiptLine("CAF-001", "Café molido tostado especial 500 g", 2m, null, 12500m, 0m, 3991m, 25000m, null),
                new ReceiptLine("PIN-002", "Piña en almíbar", 1m, null, 8200m, 820m, 1402m, 8782m, null),
                new ReceiptLine("QUE-003", "Queso campesino", 0.350m, "kg", 24000m, 0m, 0m, 8400m, null),
            ],
            36700m,
            820m,
            [new ReceiptTax("IVA", 0.19m, 30210m, 5393m)],
            5393m,
            42182m,
            -2m,
            [
                new ReceiptPayment("Efectivo", "CASH", 22180m, 30000m, 7820m, null),
                new ReceiptPayment("Tarjeta datáfono", "CARD", 20000m, null, 0m, "482913"),
            ],
            42180m,
            7820m,
            true,
            "/r/0193a2aa-0000-7000-8000-000000000001");

    /// <summary>The sample data of a template type.</summary>
    /// <param name="type">The template type.</param>
    /// <returns>The data.</returns>
    public static Dictionary<string, object?> For(string type)
    {
        var receipt = Receipt();
        var data = ReceiptTemplateData.Build(receipt);
        var business = data["business"];
        switch (type)
        {
            case PrintTemplateTypes.ZReport:
                return new Dictionary<string, object?>
                {
                    ["business"] = business,
                    ["symbol"] = "$",
                    ["session"] = new Dictionary<string, object?> { ["register"] = "Caja 1", ["number"] = "12", ["opened_at"] = "28/11/2026 07:00", ["closed_at"] = "28/11/2026 19:00", ["opened_by"] = "María Peña" },
                    ["sales"] = new Dictionary<string, object?> { ["count"] = "48", ["gross"] = "1.250.300", ["discounts"] = "12.000", ["voids_count"] = "1", ["voids_amount"] = "8.500", ["first_ticket"] = "A-1001", ["last_ticket"] = "A-1048" },
                    ["taxes"] = new List<object?> { new Dictionary<string, object?> { ["name"] = "IVA", ["rate"] = "19%", ["amount"] = "199.633" } },
                    ["methods"] = new List<object?>
                    {
                        new Dictionary<string, object?> { ["name"] = "Efectivo", ["expected"] = "850.300" },
                        new Dictionary<string, object?> { ["name"] = "Tarjeta datáfono", ["expected"] = "400.000" },
                    },
                    ["cash"] = new Dictionary<string, object?> { ["opening_float"] = "100.000", ["cash_sales"] = "850.300", ["movements_in"] = "0", ["movements_out"] = "200.000", ["expected"] = "750.300", ["counted"] = "749.300", ["difference"] = "-1.000" },
                };
            case PrintTemplateTypes.CashMovement:
                return new Dictionary<string, object?>
                {
                    ["business"] = business,
                    ["symbol"] = "$",
                    ["type_label"] = "RETIRO",
                    ["number"] = "3",
                    ["created_at"] = "28/11/2026 15:30",
                    ["register"] = "Caja 1",
                    ["cashier"] = "María Peña",
                    ["reason"] = "Retiro a bóveda",
                    ["note"] = "Cambio de turno",
                    ["amount"] = "200.000",
                };
            default:
                return data;
        }
    }
}
