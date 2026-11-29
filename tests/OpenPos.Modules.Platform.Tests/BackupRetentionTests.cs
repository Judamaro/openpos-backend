// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Tests;

public sealed class BackupRetentionTests
{
    private static readonly DateTimeOffset Today = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static List<RetentionCandidate> OnePerDay(int days) =>
        [.. Enumerable.Range(0, days).Select(offset => new RetentionCandidate(Guid.CreateVersion7(), Today.AddDays(-offset)))];

    private static HashSet<DateOnly> KeptDays(List<RetentionCandidate> candidates, IReadOnlyList<Guid> pruned) =>
        [.. candidates.Where(candidate => !pruned.Contains(candidate.Id)).Select(candidate => DateOnly.FromDateTime(candidate.FinishedAt.UtcDateTime))];

    [Fact]
    public void SelectToPrune_WithDailyBackupsFor100Days_KeepsSevenDailyFourWeeklyAndTheMonthlyOnes()
    {
        var candidates = OnePerDay(100);

        var pruned = BackupRetention.SelectToPrune(candidates, 7, 4, 12, TimeZoneInfo.Utc);
        var kept = KeptDays(candidates, pruned);

        var expected = new HashSet<DateOnly>
        {
            // the last seven days
            new(2026, 11, 28), new(2026, 11, 27), new(2026, 11, 26), new(2026, 11, 25), new(2026, 11, 24), new(2026, 11, 23), new(2026, 11, 22),
            // the newest backup of each of the previous ISO weeks (weeks 47 and 48 are already covered)
            new(2026, 11, 15), new(2026, 11, 8),
            // the newest backup of each earlier month
            new(2026, 10, 31), new(2026, 9, 30), new(2026, 8, 31),
        };
        Assert.Equal(expected, kept);
        Assert.Equal(100 - expected.Count, pruned.Count);
    }

    [Fact]
    public void SelectToPrune_WithOnlyDailyRetention_KeepsTheNewestBackupOfEachDay()
    {
        var candidates = new List<RetentionCandidate>
        {
            new(Guid.CreateVersion7(), Today),
            new(Guid.CreateVersion7(), Today.AddHours(-3)),
            new(Guid.CreateVersion7(), Today.AddDays(-1)),
            new(Guid.CreateVersion7(), Today.AddDays(-1).AddHours(-5)),
            new(Guid.CreateVersion7(), Today.AddDays(-2)),
        };

        var pruned = BackupRetention.SelectToPrune(candidates, 2, 0, 0, TimeZoneInfo.Utc);

        Assert.Equal(new[] { candidates[1].Id, candidates[3].Id, candidates[4].Id }.Order(), pruned.Order());
        Assert.Equal(3, pruned.Count);
    }

    [Fact]
    public void SelectToPrune_WithNoDailyWeeklyOrMonthlySlots_StillKeepsTheLatestBackup()
    {
        var candidates = OnePerDay(5);

        var pruned = BackupRetention.SelectToPrune(candidates, 0, 0, 0, TimeZoneInfo.Utc);

        Assert.Equal(4, pruned.Count);
        Assert.DoesNotContain(candidates[0].Id, pruned);
    }

    [Fact]
    public void SelectToPrune_WithoutBackups_PrunesNothing() =>
        Assert.Empty(BackupRetention.SelectToPrune([], 7, 4, 12, TimeZoneInfo.Utc));

    [Fact]
    public void SelectToPrune_InTheBusinessTimeZone_CutsDaysAtLocalMidnight()
    {
        var bogota = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");
        var lateEvening = new RetentionCandidate(Guid.CreateVersion7(), new DateTimeOffset(2026, 11, 28, 3, 0, 0, TimeSpan.Zero));
        var earlyMorning = new RetentionCandidate(Guid.CreateVersion7(), new DateTimeOffset(2026, 11, 27, 6, 0, 0, TimeSpan.Zero));

        var pruned = BackupRetention.SelectToPrune([lateEvening, earlyMorning], 5, 0, 0, bogota);

        // 03:00 UTC on the 28th is 22:00 of the 27th in Bogota: both belong to the same local day, so only the newest stays.
        Assert.Equal([earlyMorning.Id], pruned);
    }

    [Fact]
    public void SelectExpiredOnDemand_PrunesOnlyBackupsOlderThanThirtyDays()
    {
        var fresh = new RetentionCandidate(Guid.CreateVersion7(), Today.AddDays(-29));
        var old = new RetentionCandidate(Guid.CreateVersion7(), Today.AddDays(-31));

        Assert.Equal([old.Id], BackupRetention.SelectExpiredOnDemand([fresh, old], Today));
    }
}
