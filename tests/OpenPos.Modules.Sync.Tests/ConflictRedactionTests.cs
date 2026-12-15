// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

public sealed class ConflictRedactionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private const string Duplicate =
        """{"id":"0193a000-0000-7000-8000-000000000001","name":"Ana","document_type":"CC","document_number":"123","phone":"+573001112233","email":"a@x.co"}""";

    [Fact]
    public void RedactClientVersion_PersonalFields_AreNull_AndTheIdStays()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(ConflictRedaction.RedactClientVersion(Duplicate))!.AsObject();

        Assert.Equal("0193a000-0000-7000-8000-000000000001", json["id"]!.GetValue<string>());
        foreach (var field in ConflictRedaction.PersonalFields)
        {
            Assert.True(json.ContainsKey(field));
            Assert.Null(json[field]);
        }
    }

    [Fact]
    public void RedactClientVersion_RecordsWhetherThereWasAPhone_AndNothingElseThatIsPersonal()
    {
        var withPhone = System.Text.Json.Nodes.JsonNode.Parse(ConflictRedaction.RedactClientVersion(Duplicate))!.AsObject();
        var emptyPhone = System.Text.Json.Nodes.JsonNode.Parse(ConflictRedaction.RedactClientVersion("""{"id":"x","phone":""}"""))!.AsObject();
        var noPhone = System.Text.Json.Nodes.JsonNode.Parse(ConflictRedaction.RedactClientVersion("""{"id":"x","email":"a@x.co"}"""))!.AsObject();

        Assert.True(withPhone[ConflictRedaction.HadPhoneMarker]!.GetValue<bool>());
        Assert.False(emptyPhone[ConflictRedaction.HadPhoneMarker]!.GetValue<bool>());
        Assert.False(noPhone[ConflictRedaction.HadPhoneMarker]!.GetValue<bool>());
    }

    [Fact]
    public void RedactClientVersion_AbsentFields_AreNotAdded()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(ConflictRedaction.RedactClientVersion("""{"id":"x","name":"Ana"}"""))!.AsObject();

        Assert.False(json.ContainsKey("phone"));
        Assert.Null(json["name"]);
    }

    [Fact]
    public void RedactClientVersion_NotAnObject_IsReturnedUnchanged() => Assert.Equal("[1]", ConflictRedaction.RedactClientVersion("[1]"));

    [Fact]
    public void RedactPersonalData_ADuplicate_ChangesOnce()
    {
        var conflict = SyncConflict.Raise(Guid.NewGuid(), SyncConflictKinds.CustomerDuplicate, "customer", Guid.NewGuid(), Guid.NewGuid(), null, Duplicate, "{}");

        Assert.True(conflict.RedactPersonalData(Now));
        var redacted = conflict.ClientVersion;
        Assert.False(conflict.RedactPersonalData(Now.AddDays(1)));

        Assert.Equal(Now, conflict.PiiRedactedAt);
        Assert.Equal(redacted, conflict.ClientVersion);
        Assert.DoesNotContain("Ana", conflict.ClientVersion);
    }

    [Fact]
    public void RedactPersonalData_OtherKinds_AreLeftAlone()
    {
        var conflict = SyncConflict.Raise(Guid.NewGuid(), SyncConflictKinds.CustomerMissing, "sale", Guid.NewGuid(), Guid.NewGuid(), null, """{"customer_id":"x"}""", "{}");

        Assert.False(conflict.RedactPersonalData(Now));

        Assert.Null(conflict.PiiRedactedAt);
    }
}
