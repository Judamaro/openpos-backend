// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>
/// A cash movement of a session (CAJ-04): money put in or taken out of the drawer. Immutable: it is corrected with an inverse movement that
/// references it (<see cref="ReversesId"/>); an original that has been reversed is the one a reversal points to.
/// </summary>
public sealed class CashMovement : Entity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CashMovement()
    {
    }

    /// <summary>Gets the session the movement belongs to.</summary>
    public Guid SessionId { get; private set; }

    /// <summary>Gets the number, sequential inside the session, for the printable voucher (RN-4).</summary>
    public int Number { get; private set; }

    /// <summary>Gets the direction.</summary>
    public MovementType Type { get; private set; }

    /// <summary>Gets the positive amount.</summary>
    public decimal Amount { get; private set; }

    /// <summary>Gets the code of the reason.</summary>
    public string ReasonCode { get; private set; } = string.Empty;

    /// <summary>Gets the free-form note.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets the type of the document the movement refers to.</summary>
    public string? ReferenceType { get; private set; }

    /// <summary>Gets the id of the document the movement refers to.</summary>
    public Guid? ReferenceId { get; private set; }

    /// <summary>Gets the movement this one reverses, or <c>null</c>.</summary>
    public Guid? ReversesId { get; private set; }

    /// <summary>Gets the user that authorized the movement, or <c>null</c>.</summary>
    public Guid? AuthorizedBy { get; private set; }

    /// <summary>Gets whether this is the withdrawal to the vault that the closing records by itself (CAJ-02 RN-5).</summary>
    public bool IsAutomatic { get; private set; }

    /// <summary>Gets whether the movement reached a session that was already closed (it was recorded offline, OFF-02 RN-9).</summary>
    public bool LateSync { get; private set; }

    /// <summary>Gets the direction an inverse movement has.</summary>
    public MovementType InverseType => Type == MovementType.In ? MovementType.Out : MovementType.In;

    /// <summary>Creates a movement after checking the reason, the amount, the note and the reference.</summary>
    /// <param name="id">The requested id, or <c>null</c> to generate one.</param>
    /// <param name="sessionId">The session.</param>
    /// <param name="number">The sequential number inside the session.</param>
    /// <param name="type">The direction.</param>
    /// <param name="amount">The positive amount, with at most 4 decimals.</param>
    /// <param name="reason">The reason of the catalog.</param>
    /// <param name="note">The free-form note.</param>
    /// <param name="referenceType">The type of the referenced document.</param>
    /// <param name="referenceId">The id of the referenced document.</param>
    /// <param name="reversesId">The movement being reversed, or <c>null</c>.</param>
    /// <param name="authorizedBy">The user that authorized the movement, or <c>null</c>.</param>
    /// <param name="isAutomatic">Whether it is the vault drop recorded by the closing.</param>
    /// <param name="offline">Whether a terminal recorded it offline: the money already moved, so the catalog checks of the reason are skipped.</param>
    /// <param name="lateSync">Whether the session was already closed when the movement arrived.</param>
    /// <returns>The movement, or a validation error.</returns>
    public static Result<CashMovement> Create(
        Guid? id,
        Guid sessionId,
        int number,
        MovementType type,
        decimal amount,
        CashMovementReason reason,
        string? note,
        string? referenceType,
        Guid? referenceId,
        Guid? reversesId,
        Guid? authorizedBy,
        bool isAutomatic = false,
        bool offline = false,
        bool lateSync = false)
    {
        // A reversal mirrors the original (its reason may only allow the opposite direction) and the closing's vault drop must not
        // depend on the reason being active: both skip the catalog checks that guard ordinary movements.
        var ordinary = reversesId is null && !isAutomatic && !offline;

        if (amount <= 0 || decimal.Round(amount, 4) != amount)
        {
            return CashMovementErrors.InvalidAmount();
        }

        if (ordinary && !reason.IsActive)
        {
            return CashMovementErrors.UnknownReason(reason.Code);
        }

        if (ordinary && !reason.Allows(type))
        {
            return CashMovementErrors.ReasonDirectionMismatch(reason.Name);
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is { Length: > 500 })
        {
            return CashMovementErrors.NoteTooLong();
        }

        if (ordinary && reason.RequiresNote && trimmedNote is null)
        {
            return CashMovementErrors.ReasonNoteRequired(reason.Name);
        }

        if ((referenceType is null) != (referenceId is null))
        {
            return CashMovementErrors.ReferenceIncomplete();
        }

        if (referenceType is { Length: > 40 })
        {
            return CashMovementErrors.ReferenceTypeTooLong();
        }

        return new CashMovement
        {
            Id = id ?? Guid.CreateVersion7(),
            SessionId = sessionId,
            Number = number,
            Type = type,
            Amount = amount,
            ReasonCode = reason.Code,
            Note = trimmedNote,
            ReferenceType = referenceType?.Trim(),
            ReferenceId = referenceId,
            ReversesId = reversesId,
            AuthorizedBy = authorizedBy,
            IsAutomatic = isAutomatic,
            LateSync = lateSync,
        };
    }
}
