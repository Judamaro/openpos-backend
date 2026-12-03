// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>A configurable reason for stock adjustments (INV-01 RN-2).</summary>
public sealed class AdjustmentReason : AuditedRow
{
    /// <summary>Minimum length, once trimmed, of the note a reason that requires one.</summary>
    public const int MinNoteLength = 10;

    /// <summary>Required by Entity Framework Core.</summary>
    private AdjustmentReason()
    {
    }

    /// <summary>Gets the stable code of the reason (primary key, upper snake case).</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name of the reason.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets which delta signs the reason accepts.</summary>
    public ReasonDirection Direction { get; private set; }

    /// <summary>Gets a value indicating whether an adjustment with this reason must carry a note.</summary>
    public bool RequiresNote { get; private set; }

    /// <summary>Gets a value indicating whether the reason can still be chosen for new adjustments.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Gets the position of the reason in the catalog listing.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Creates a reason.</summary>
    /// <param name="code">Stable code of the reason.</param>
    /// <param name="name">Display name.</param>
    /// <param name="direction">Delta signs the reason accepts.</param>
    /// <param name="requiresNote">Whether adjustments with this reason need a note.</param>
    /// <param name="sortOrder">Position in the catalog listing.</param>
    /// <returns>The new active reason.</returns>
    public static AdjustmentReason Create(string code, string name, ReasonDirection direction, bool requiresNote, int sortOrder = 0) =>
        new() { Code = code, Name = name, Direction = direction, RequiresNote = requiresNote, SortOrder = sortOrder };

    /// <summary>A reason that requires a note (Otro) needs at least ten characters once trimmed: REASON_REQUIRED.</summary>
    /// <param name="note">The note of the adjustment, if any.</param>
    /// <returns>Success, or REASON_REQUIRED when the note is missing or too short.</returns>
    public Result CheckNote(string? note) =>
        RequiresNote && (note?.Trim().Length ?? 0) < MinNoteLength
            ? StockAdjustmentErrors.ReasonNoteRequired(Name, MinNoteLength)
            : Result.Success();

    /// <summary>An OUT reason only takes negative deltas, an IN reason positive ones.</summary>
    /// <param name="delta">The signed quantity change of a line.</param>
    /// <returns>True when the reason accepts the sign of <paramref name="delta"/>.</returns>
    public bool AllowsDelta(decimal delta) =>
        Direction == ReasonDirection.Both || (Direction == ReasonDirection.In ? delta > 0 : delta < 0);
}
