// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Domain;

public enum ReasonDirection
{
    In,
    Out,
    Both,
}

/// <summary>A configurable reason for stock adjustments (INV-01 RN-2).</summary>
public sealed class AdjustmentReason
{
    public const int MinNoteLength = 10;

    private AdjustmentReason()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public ReasonDirection Direction { get; private set; }

    public bool RequiresNote { get; private set; }

    public bool IsActive { get; private set; } = true;

    public int SortOrder { get; private set; }

    public static AdjustmentReason Create(string code, string name, ReasonDirection direction, bool requiresNote, int sortOrder = 0) =>
        new() { Code = code, Name = name, Direction = direction, RequiresNote = requiresNote, SortOrder = sortOrder };

    /// <summary>A reason that requires a note (Otro) needs at least ten characters once trimmed: REASON_REQUIRED.</summary>
    public Result CheckNote(string? note) =>
        RequiresNote && (note?.Trim().Length ?? 0) < MinNoteLength
            ? Error.From(ErrorCodes.ReasonRequired, detail: $"The reason '{Name}' needs a note of at least {MinNoteLength} characters")
            : Result.Success();

    /// <summary>An OUT reason only takes negative deltas, an IN reason positive ones.</summary>
    public bool AllowsDelta(decimal delta) =>
        Direction == ReasonDirection.Both || (Direction == ReasonDirection.In ? delta > 0 : delta < 0);
}
