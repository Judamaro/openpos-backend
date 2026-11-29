// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Tests;

public sealed class BackupManifestTests
{
    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Migrations(params (string Schema, string[] Ids)[] schemas) =>
        schemas.ToDictionary(schema => schema.Schema, schema => (IReadOnlyList<string>)schema.Ids);

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Code = Migrations(("platform", ["001_Initial", "002_Assets"]), ("sales", ["001_Initial"]));

    [Fact]
    public void SchemasAhead_WhenTheBackupHasAMigrationTheCodeDoesNotKnow_ListsThatSchema()
    {
        var backup = Migrations(("platform", ["001_Initial", "002_Assets", "003_Future"]), ("sales", ["001_Initial"]));

        Assert.Equal(["platform"], BackupManifest.SchemasAhead(backup, Code));
    }

    [Fact]
    public void SchemasAhead_WhenTheBackupHasASchemaTheCodeDoesNotHave_ListsThatSchema()
    {
        var backup = Migrations(("platform", ["001_Initial"]), ("loyalty", ["001_Initial"]));

        Assert.Equal(["loyalty"], BackupManifest.SchemasAhead(backup, Code));
    }

    [Fact]
    public void SchemasAhead_WhenTheBackupIsOlderOrEqual_IsEmpty()
    {
        Assert.Empty(BackupManifest.SchemasAhead(Code, Code));
        Assert.Empty(BackupManifest.SchemasAhead(Migrations(("platform", ["001_Initial"])), Code));
    }

    [Fact]
    public void IsOlder_WhenTheCodeHasMigrationsTheBackupLacks_IsTrue()
    {
        Assert.True(BackupManifest.IsOlder(Migrations(("platform", ["001_Initial"]), ("sales", ["001_Initial"])), Code));
        Assert.True(BackupManifest.IsOlder(Migrations(("platform", ["001_Initial", "002_Assets"])), Code));
    }

    [Fact]
    public void IsOlder_WhenTheBackupHasEveryMigrationOfTheCode_IsFalse() =>
        Assert.False(BackupManifest.IsOlder(Code, Code));

    [Fact]
    public async Task ReadAsync_AfterToJson_RoundTripsTheManifest()
    {
        var manifest = new BackupManifest(
            1,
            new DateTimeOffset(2026, 11, 28, 3, 0, 0, TimeSpan.Zero),
            "1.0.0",
            Code,
            [new ManifestTable("platform", "assets", "data/platform.assets.bin", 3, 120, new string('a', 64), [new ManifestColumn("id", "uuid")])],
            [new ManifestAsset(Guid.Empty, "ab/cd", 10, new string('b', 64))]);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(manifest.ToJson()));
        var read = await BackupManifest.ReadAsync(stream, CancellationToken.None);

        Assert.Contains("\"format_version\": 1", manifest.ToJson());
        Assert.Contains("\"schema_version\"", manifest.ToJson());
        Assert.Equal(manifest.CreatedAt, read.CreatedAt);
        Assert.Equal("data/platform.assets.bin", read.Tables[0].File);
        Assert.Equal(["001_Initial", "002_Assets"], read.SchemaVersion["platform"]);
        Assert.Equal("ab/cd", read.Assets[0].Path);
    }

    [Fact]
    public async Task ReadAsync_WithNotAManifest_ThrowsInvalidData()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("not json"));

        await Assert.ThrowsAsync<InvalidDataException>(() => BackupManifest.ReadAsync(stream, CancellationToken.None));
    }
}
