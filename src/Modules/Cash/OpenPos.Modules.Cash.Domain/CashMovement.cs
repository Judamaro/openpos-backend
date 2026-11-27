// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Domain;

public enum MovementType
{
    In,
    Out,
}

public enum ReasonDirection
{
    In,
    Out,
    Both,
}

public enum ReasonStatus
{
    Active,
    Inactive,
}

/// <summary>Catalog of reasons of a cash movement (CAJ-04 RN-1).</summary>
public sealed class CashMovementReason
{
    private CashMovementReason()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public ReasonDirection Direction { get; private set; }

    public bool RequiresNote { get; private set; }

    public ReasonStatus Status { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive => Status == ReasonStatus.Active;

    public bool Allows(MovementType type) =>
        Direction == ReasonDirection.Both || (Direction == ReasonDirection.In) == (type == MovementType.In);

    public const string VaultDrop = "VAULT_DROP";

    public static CashMovementReason Define(string code, string name, ReasonDirection direction, bool requiresNote, int sortOrder) =>
        new() { Code = code, Name = name, Direction = direction, RequiresNote = requiresNote, Status = ReasonStatus.Active, SortOrder = sortOrder };
}

/// <summary>
/// A cash movement of a session (CAJ-04): money put in or taken out of the drawer. Immutable: it is corrected with an inverse movement that
/// references it (<see cref="ReversesId"/>); an original that has been reversed is the one a reversal points to.
/// </summary>
public sealed class CashMovement : Entity<Guid>
{
    private CashMovement()
    {
    }

    public Guid SessionId { get; private set; }

    /// <summary>Sequential inside the session, for the printable voucher (RN-4).</summary>
    public int Number { get; private set; }

    public MovementType Type { get; private set; }

    public decimal Amount { get; private set; }

    public string ReasonCode { get; private set; } = string.Empty;

    public string? Note { get; private set; }

    public string? ReferenceType { get; private set; }

    public Guid? ReferenceId { get; private set; }

    public Guid? ReversesId { get; private set; }

    public Guid? AuthorizedBy { get; private set; }

    /// <summary>True for the withdrawal to the vault that the closing records by itself (CAJ-02 RN-5).</summary>
    public bool IsAutomatic { get; private set; }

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
        bool isAutomatic = false)
    {
        // A reversal mirrors the original (its reason may only allow the opposite direction) and the closing's vault drop must not
        // depend on the reason being active: both skip the catalog checks that guard ordinary movements.
        var ordinary = reversesId is null && !isAutomatic;

        if (amount <= 0 || decimal.Round(amount, 4) != amount)
        {
            return Error.Validation("amount", "must be greater than zero with at most 4 decimals", "invalid_amount");
        }

        if (ordinary && !reason.IsActive)
        {
            return Error.Validation("reason_code", $"the reason '{reason.Code}' is not active", "unknown_reason");
        }

        if (ordinary && !reason.Allows(type))
        {
            return Error.Validation("reason_code", $"the reason '{reason.Name}' does not allow this direction", "reason_direction_mismatch");
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is { Length: > 500 })
        {
            return Error.Validation("note", "must not exceed 500 characters", "too_long");
        }

        if (ordinary && reason.RequiresNote && trimmedNote is null)
        {
            return Error.From(ErrorCodes.ReasonRequired, detail: $"The reason '{reason.Name}' needs a note");
        }

        if ((referenceType is null) != (referenceId is null))
        {
            return Error.Validation("reference_id", "reference_type and reference_id go together", "invalid");
        }

        if (referenceType is { Length: > 40 })
        {
            return Error.Validation("reference_type", "must not exceed 40 characters", "too_long");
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
        };
    }

    /// <summary>The direction an inverse movement has.</summary>
    public MovementType InverseType => Type == MovementType.In ? MovementType.Out : MovementType.In;
}
