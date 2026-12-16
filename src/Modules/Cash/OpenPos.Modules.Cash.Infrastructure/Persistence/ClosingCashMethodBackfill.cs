// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence;

/// <summary>
/// Backfill of <c>cash_sessions.closing_cash_method_id</c> for the sessions closed before the column existed (ADR 0017 section 14): it is set only when
/// exactly one of the stored totals of the session belongs to a method whose kind is CASH; any other session stays NULL and is never guessed.
/// Idempotent: it only touches CLOSED sessions whose column is still NULL.
/// </summary>
public static class ClosingCashMethodBackfill
{
    /// <summary>The SQL of the backfill, run by the <c>BackfillClosingCashMethod</c> migration.</summary>
    public const string Sql =
        """
        UPDATE cash.cash_sessions AS session
           SET closing_cash_method_id = single_cash.payment_method_id
          FROM (SELECT total.session_id, (array_agg(total.payment_method_id))[1] AS payment_method_id
                  FROM cash.cash_session_method_totals AS total
                  JOIN cash.payment_methods AS method ON method.id = total.payment_method_id
                 WHERE method.kind = 'CASH'
                 GROUP BY total.session_id
                HAVING count(*) = 1) AS single_cash
         WHERE session.id = single_cash.session_id
           AND session.status = 'CLOSED'
           AND session.closing_cash_method_id IS NULL;
        """;
}
