// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

public sealed class ExportJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_StartsPendingAndIsNotDownloadable()
    {
        var job = ExportJob.Create(Guid.NewGuid(), "sales", "{}", "CSV", ',', "A4", 20000, Guid.NewGuid(), Now);

        Assert.Equal(ExportJobStatus.Pending, job.Status);
        Assert.False(job.IsDownloadable(Now));
        Assert.False(job.IsExpired(Now));
    }

    [Fact]
    public void Retention_IsTwentyFourHours()
    {
        Assert.Equal(TimeSpan.FromHours(24), ExportJob.Retention);
    }
}
