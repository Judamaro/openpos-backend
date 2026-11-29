// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>
/// Grandfather-father-son retention (SEG-02 RN-1) of the scheduled backups: the newest backup of each of the last N business days, of each of the last N ISO
/// weeks and of each of the last N calendar months is kept; every other one is pruned. The most recent backup is always kept. Manual and pre-restore backups
/// are kept for <see cref="OnDemandRetentionDays"/> days.
/// </summary>
public static class BackupRetention
{
    /// <summary>Days a manual or pre-restore backup is kept: the daily, weekly and monthly slots belong to the scheduled backups, so an administrator's safety copy is never pushed out by the nightly one.</summary>
    public const int OnDemandRetentionDays = 30;

    /// <summary>Chooses which completed backups to delete.</summary>
    /// <param name="candidates">The completed backups.</param>
    /// <param name="daily">How many daily backups to keep.</param>
    /// <param name="weekly">How many weekly backups to keep.</param>
    /// <param name="monthly">How many monthly backups to keep.</param>
    /// <param name="timeZone">The business time zone that defines the day, week and month cuts.</param>
    /// <returns>The identifiers of the backups to prune.</returns>
    public static IReadOnlyList<Guid> SelectToPrune(IEnumerable<RetentionCandidate> candidates, int daily, int weekly, int monthly, TimeZoneInfo timeZone)
    {
        var ordered = candidates.OrderByDescending(candidate => candidate.FinishedAt).ThenByDescending(candidate => candidate.Id).ToList();
        if (ordered.Count == 0)
        {
            return [];
        }

        var keep = new HashSet<Guid> { ordered[0].Id };
        KeepNewestPerBucket(ordered, daily, candidate => LocalDate(candidate, timeZone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), keep);
        KeepNewestPerBucket(ordered, weekly, candidate =>
        {
            var date = LocalDate(candidate, timeZone);
            return $"{ISOWeek.GetYear(date.ToDateTime(TimeOnly.MinValue))}-W{ISOWeek.GetWeekOfYear(date.ToDateTime(TimeOnly.MinValue)):00}";
        }, keep);
        KeepNewestPerBucket(ordered, monthly, candidate => LocalDate(candidate, timeZone).ToString("yyyy-MM", CultureInfo.InvariantCulture), keep);
        return ordered.Where(candidate => !keep.Contains(candidate.Id)).Select(candidate => candidate.Id).ToList();
    }

    /// <summary>Chooses which manual and pre-restore backups are older than <see cref="OnDemandRetentionDays"/>.</summary>
    /// <param name="candidates">The completed manual and pre-restore backups.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The identifiers of the backups to prune.</returns>
    public static IReadOnlyList<Guid> SelectExpiredOnDemand(IEnumerable<RetentionCandidate> candidates, DateTimeOffset now) =>
        [.. candidates.Where(candidate => now - candidate.FinishedAt > TimeSpan.FromDays(OnDemandRetentionDays)).Select(candidate => candidate.Id)];

    private static DateOnly LocalDate(RetentionCandidate candidate, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(candidate.FinishedAt, timeZone).DateTime);

    private static void KeepNewestPerBucket(List<RetentionCandidate> ordered, int count, Func<RetentionCandidate, string> bucketOf, HashSet<Guid> keep)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in ordered)
        {
            var bucket = bucketOf(candidate);
            if (seen.Contains(bucket))
            {
                continue;
            }

            if (seen.Count >= count)
            {
                break;
            }

            seen.Add(bucket);
            keep.Add(candidate.Id);
        }
    }
}
