// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

/// <summary>OFF-03 RN-4 and RN-6: what each kind of conflict accepts, the note, a conflict that was already resolved and the 48 hours.</summary>
public sealed class ConflictResolutionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static SyncConflict Open(string kind, string serverVersion = "{}", string clientVersion = "{}") =>
        SyncConflict.Raise(Guid.NewGuid(), kind, "customer", Guid.NewGuid(), Guid.NewGuid(), null, clientVersion, serverVersion);

    public static TheoryData<string, string, bool> Matrix() =>
        new()
        {
            { SyncConflictKinds.TotalsMismatch, SyncResolutions.KeepClient, true },
            { SyncConflictKinds.TotalsMismatch, SyncResolutions.Discard, true },
            { SyncConflictKinds.TotalsMismatch, SyncResolutions.Merge, false },
            { SyncConflictKinds.TotalsMismatch, SyncResolutions.KeepServer, false },
            { SyncConflictKinds.CouponOveruse, SyncResolutions.KeepClient, true },
            { SyncConflictKinds.CouponOveruse, SyncResolutions.Discard, true },
            { SyncConflictKinds.CouponOveruse, SyncResolutions.KeepServer, false },
            { SyncConflictKinds.CustomerMissing, SyncResolutions.KeepClient, true },
            { SyncConflictKinds.CustomerMissing, SyncResolutions.Discard, true },
            { SyncConflictKinds.CustomerMissing, SyncResolutions.Merge, false },
            { SyncConflictKinds.CustomerDuplicate, SyncResolutions.Merge, true },
            { SyncConflictKinds.CustomerDuplicate, SyncResolutions.KeepClient, true },
            { SyncConflictKinds.CustomerDuplicate, SyncResolutions.KeepServer, true },
            { SyncConflictKinds.CustomerDuplicate, SyncResolutions.Discard, false },
        };

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Each_kind_accepts_only_its_resolutions(string kind, string resolution, bool allowed)
    {
        var conflict = Open(kind);

        var result = conflict.Resolve(resolution, null, "ok", Guid.NewGuid(), Now);

        Assert.Equal(allowed, result.IsSuccess);
        if (allowed)
        {
            Assert.Equal(SyncConflict.Resolved, conflict.Status);
            Assert.Equal(resolution, conflict.Resolution);
        }
        else
        {
            Assert.Equal(ErrorCodes.ResolutionNotAllowed, result.Error.Code);
            Assert.Equal(SyncConflict.Open, conflict.Status);
            Assert.Null(conflict.Resolution);
        }
    }

    [Fact]
    public void An_unknown_or_missing_resolution_is_not_allowed()
    {
        Assert.Equal(ErrorCodes.ResolutionNotAllowed, Open(SyncConflictKinds.TotalsMismatch).Resolve("FIX", null, "ok", null, Now).Error.Code);
        Assert.Equal(ErrorCodes.ResolutionNotAllowed, Open(SyncConflictKinds.TotalsMismatch).Resolve(null, null, "ok", null, Now).Error.Code);
    }

    [Fact]
    public void The_resolution_is_case_insensitive_and_records_who_when_and_the_trimmed_note()
    {
        var by = Guid.NewGuid();
        var conflict = Open(SyncConflictKinds.CouponOveruse);

        var result = conflict.Resolve("keep_client", null, "  ya se cobró  ", by, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(SyncResolutions.KeepClient, conflict.Resolution);
        Assert.Equal("ya se cobró", conflict.Note);
        Assert.Equal(by, conflict.ResolvedBy);
        Assert.Equal(Now, conflict.ResolvedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void The_note_is_required(string? note)
    {
        var conflict = Open(SyncConflictKinds.TotalsMismatch);

        var result = conflict.Resolve(SyncResolutions.Discard, null, note, null, Now);

        Assert.Equal("note", result.Error.Errors![0].Field);
        Assert.Equal(SyncConflict.Open, conflict.Status);
    }

    [Fact]
    public void The_note_has_at_most_500_characters()
    {
        Assert.True(Open(SyncConflictKinds.TotalsMismatch).Resolve(SyncResolutions.Discard, null, new string('x', 500), null, Now).IsSuccess);
        Assert.Equal("note", Open(SyncConflictKinds.TotalsMismatch).Resolve(SyncResolutions.Discard, null, new string('x', 501), null, Now).Error.Errors![0].Field);
    }

    [Fact]
    public void A_resolved_conflict_cannot_be_resolved_again()
    {
        var conflict = Open(SyncConflictKinds.TotalsMismatch);
        conflict.Resolve(SyncResolutions.Discard, null, "primera", null, Now);

        var again = conflict.Resolve(SyncResolutions.KeepClient, null, "segunda", null, Now.AddMinutes(1));

        Assert.Equal(ErrorCodes.ConflictAlreadyResolved, again.Error.Code);
        Assert.Equal(SyncResolutions.Discard, conflict.Resolution);
        Assert.Equal("primera", conflict.Note);
    }

    [Fact]
    public void The_merge_target_is_kept_only_for_a_merge()
    {
        var target = Guid.NewGuid();
        var merged = Open(SyncConflictKinds.CustomerDuplicate);
        var kept = Open(SyncConflictKinds.CustomerDuplicate);

        merged.Resolve(SyncResolutions.Merge, target, "mismo cliente", null, Now);
        kept.Resolve(SyncResolutions.KeepServer, target, "otro", null, Now);

        Assert.Equal(target, merged.MergeTargetId);
        Assert.Null(kept.MergeTargetId);
    }

    [Fact]
    public void Only_an_open_conflict_older_than_48_hours_is_overdue()
    {
        var conflict = Open(SyncConflictKinds.TotalsMismatch);
        typeof(SyncConflict).GetProperty(nameof(SyncConflict.CreatedAt))!.SetValue(conflict, Now.AddHours(-48).AddSeconds(-1));

        Assert.True(conflict.IsOverdue(Now));
        Assert.False(conflict.IsOverdue(Now.AddHours(-1)));

        conflict.Resolve(SyncResolutions.Discard, null, "ok", null, Now);

        Assert.False(conflict.IsOverdue(Now));
    }

    [Fact]
    public void The_version_of_the_if_match_must_be_the_stored_one()
    {
        var conflict = Open(SyncConflictKinds.TotalsMismatch);

        Assert.True(conflict.EnsureVersion(0).IsSuccess);
        Assert.Equal(ErrorCodes.VersionMismatch, conflict.EnsureVersion(3).Error.Code);
    }
}
