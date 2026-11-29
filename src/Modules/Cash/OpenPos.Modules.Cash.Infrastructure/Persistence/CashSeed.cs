// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence;

/// <summary>Reference data of the module (idempotent SQL): the default payment methods (PAG-01) and the reasons of cash movements (CAJ-04 RN-1).</summary>
public static class CashSeed
{
    /// <summary>Gets the payment methods sql.</summary>
    public static readonly string PaymentMethodsSql =
        $"""
        INSERT INTO cash.payment_methods (id, code, name, kind, requires_reference, opens_drawer, plugin_provider, sort_order, status, branch_ids, created_at, updated_at, created_by, version) VALUES
            ('{PaymentMethodIds.Cash}', 'cash', 'Efectivo', 'CASH', false, true, NULL, 1, 'ACTIVE', NULL, now(), now(), NULL, 1),
            ('{PaymentMethodIds.Card}', 'card', 'Tarjeta datáfono', 'CARD', true, false, NULL, 2, 'ACTIVE', NULL, now(), now(), NULL, 1),
            ('{PaymentMethodIds.Transfer}', 'transfer', 'Transferencia', 'TRANSFER', true, false, NULL, 3, 'ACTIVE', NULL, now(), now(), NULL, 1)
        ON CONFLICT (id) DO NOTHING;
        """;

    /// <summary>SQL that seeds the cash movement reasons.</summary>
    public const string MovementReasonsSql =
        """
        INSERT INTO cash.cash_movement_reasons (code, name, direction, requires_note, status, sort_order) VALUES
            ('VAULT_DROP', 'Retiro a bóveda', 'OUT', false, 'ACTIVE', 1),
            ('SUPPLIER_PAYMENT', 'Pago a proveedor', 'OUT', false, 'ACTIVE', 2),
            ('PETTY_EXPENSE', 'Gasto menor', 'OUT', false, 'ACTIVE', 3),
            ('FLOAT_IN', 'Ingreso de base', 'IN', false, 'ACTIVE', 4),
            ('OTHER', 'Otro', 'BOTH', true, 'ACTIVE', 5)
        ON CONFLICT (code) DO NOTHING;
        """;

    /// <summary>Restores the default payment methods (integration tests wipe the table between tests).</summary>
    public static async Task SeedPaymentMethodsAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(PaymentMethodsSql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
