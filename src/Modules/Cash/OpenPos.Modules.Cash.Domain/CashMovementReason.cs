// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Catalog of reasons of a cash movement (CAJ-04 RN-1).</summary>
public sealed class CashMovementReason : AuditedRow
{
    /// <summary>The code of the reason used by the withdrawal to the vault.</summary>
    public const string VaultDrop = "VAULT_DROP";

    /// <summary>Required by Entity Framework Core.</summary>
    private CashMovementReason()
    {
    }

    /// <summary>Gets the stable code.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the directions the reason allows.</summary>
    public ReasonDirection Direction { get; private set; }

    /// <summary>Gets whether a movement with this reason needs a note.</summary>
    public bool RequiresNote { get; private set; }

    /// <summary>Gets the status.</summary>
    public ReasonStatus Status { get; private set; }

    /// <summary>Gets the position in the catalog.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Gets whether the reason can be used in new movements.</summary>
    public bool IsActive => Status == ReasonStatus.Active;

    /// <summary>Defines an active reason.</summary>
    /// <param name="code">The stable code.</param>
    /// <param name="name">The display name.</param>
    /// <param name="direction">The directions the reason allows.</param>
    /// <param name="requiresNote">Whether a movement with this reason needs a note.</param>
    /// <param name="sortOrder">The position in the catalog.</param>
    /// <returns>The reason.</returns>
    public static CashMovementReason Define(string code, string name, ReasonDirection direction, bool requiresNote, int sortOrder) =>
        new() { Code = code, Name = name, Direction = direction, RequiresNote = requiresNote, Status = ReasonStatus.Active, SortOrder = sortOrder };

    /// <summary>Whether the reason allows a movement of the given direction.</summary>
    /// <param name="type">The direction of the movement.</param>
    /// <returns><c>true</c> when the direction is allowed.</returns>
    public bool Allows(MovementType type) =>
        Direction == ReasonDirection.Both || (Direction == ReasonDirection.In) == (type == MovementType.In);
}
