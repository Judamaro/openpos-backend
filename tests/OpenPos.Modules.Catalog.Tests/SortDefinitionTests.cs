// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Tests;

public sealed class SortDefinitionTests
{
    private sealed record Row(string Name, decimal Total, DateTime At, Guid Id);

    private static readonly SortDefinition<Row> Definition = new(
        [
            new("name", "lower(p.name)", SortType.Text, row => row.Name),
            new("total", "p.total", SortType.Decimal, row => row.Total),
            new("created_at", "p.created_at", SortType.Timestamp, row => row.At),
        ],
        new("id", "p.id", SortType.Guid, row => row.Id),
        "name");

    private static readonly Row Last = new("Ana", 12.5m, new DateTime(2026, 5, 1, 10, 30, 0, 123, DateTimeKind.Utc), Guid.Parse("0197a0a0-0000-7000-8000-000000000001"));

    private static SortPlan<Row> Plan(string? sort, string? cursor = null) => Definition.Prepare(sort, cursor).Value;

    [Theory]
    [InlineData(null, "name,id", "lower(p.name) ASC, p.id ASC")]
    [InlineData("", "name,id", "lower(p.name) ASC, p.id ASC")]
    [InlineData("-name", "-name,-id", "lower(p.name) DESC, p.id DESC")]
    [InlineData(" total , -created_at ", "total,-created_at,-id", "p.total ASC, p.created_at DESC, p.id DESC")]
    [InlineData("NAME", "name,id", "lower(p.name) ASC, p.id ASC")]
    [InlineData("total,-id", "total,-id", "p.total ASC, p.id DESC")]
    public void Prepare_WithAValidSort_NormalisesItAndBuildsTheOrderBy(string? sort, string signature, string orderBy)
    {
        var plan = Plan(sort);

        Assert.Equal(signature, plan.Signature);
        Assert.Equal(orderBy, plan.OrderBy);
        Assert.Null(plan.After);
        Assert.Equal("TRUE", plan.Keyset.Sql);
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("name,bogus")]
    [InlineData("name,-name")]
    [InlineData("name,total,created_at")]
    [InlineData("id,name")]
    [InlineData("name,")]
    [InlineData("-")]
    public void Prepare_WithAnInvalidSort_FailsWithInvalidSortOnTheSortField(string sort)
    {
        var result = Definition.Prepare(sort, null);

        Assert.True(result.IsFailure);
        Assert.Equal("VALIDATION_FAILED", result.Error.Code);
        var error = Assert.Single(result.Error.Errors!);
        Assert.Equal("sort", error.Field);
        Assert.Equal("invalid_sort", error.Code);
        Assert.Contains("name, total, created_at, id", result.Error.Detail);
    }

    [Fact]
    public void Prepare_WithACursorOfTheSameSort_DecodesThePositionAndBuildsARowComparison()
    {
        var cursor = Plan("-name").EncodeCursor(Last);

        var plan = Plan("-name", cursor);

        Assert.Equal("(lower(p.name), p.id) < (@sk0::text, @sk1::uuid)", plan.Keyset.Sql);
        Assert.Equal("Ana", plan.Keyset.Parameters["sk0"]);
        Assert.Equal(Last.Id, plan.Keyset.Parameters["sk1"]);
    }

    [Fact]
    public void Prepare_WithMixedDirections_ExpandsTheKeysetIntoOrTerms()
    {
        var cursor = Plan("-total,name").EncodeCursor(Last);

        var plan = Plan("-total,name", cursor);

        Assert.Equal(
            "((p.total < @sk0::numeric) OR (p.total = @sk0::numeric AND lower(p.name) > @sk1::text) OR (p.total = @sk0::numeric AND lower(p.name) = @sk1::text AND p.id > @sk2::uuid))",
            plan.Keyset.Sql);
        Assert.Equal(12.5m, plan.Keyset.Parameters["sk0"]);
    }

    [Fact]
    public void Prepare_WithATimestampCursor_RoundTripsTheMomentExactly()
    {
        var cursor = Plan("created_at").EncodeCursor(Last);

        var plan = Plan("created_at", cursor);

        Assert.Equal(Last.At, plan.Keyset.Parameters["sk0"]);
        Assert.Equal(DateTimeKind.Utc, ((DateTime)plan.Keyset.Parameters["sk0"]).Kind);
    }

    [Fact]
    public void Prepare_WithACursorIssuedUnderAnotherSort_FailsWithInvalidCursor()
    {
        var cursor = Plan("name").EncodeCursor(Last);

        var result = Definition.Prepare("-name", cursor);

        Assert.True(result.IsFailure);
        Assert.Equal("VALIDATION_FAILED", result.Error.Code);
        var error = Assert.Single(result.Error.Errors!);
        Assert.Equal("cursor", error.Field);
        Assert.Equal("invalid_cursor", error.Code);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("e30")]
    [InlineData("bnVsbA")]
    public void Prepare_WithACursorThatDoesNotDecode_FailsWithInvalidCursor(string cursor)
    {
        var result = Definition.Prepare(null, cursor);

        Assert.True(result.IsFailure);
        Assert.Equal("invalid_cursor", Assert.Single(result.Error.Errors!).Code);
    }

    [Fact]
    public void Prepare_WithACursorWhoseValueDoesNotParse_FailsWithInvalidCursor()
    {
        var cursor = CursorCodec.Encode(new { sort = "total,id", values = new[] { "not-a-number", Last.Id.ToString() } });

        var result = Definition.Prepare("total", cursor);

        Assert.Equal("invalid_cursor", Assert.Single(result.Error.Errors!).Code);
    }

    [Fact]
    public void Prepare_WithACursorOfTheDefaultSort_IsTheSameAsAnExplicitDefault()
    {
        var cursor = Plan(null).EncodeCursor(Last);

        Assert.True(Definition.Prepare("name", cursor).IsSuccess);
        Assert.True(Definition.Prepare("name,id", cursor).IsSuccess);
    }

    [Fact]
    public void Description_ListsTheAllowedFieldsAndTheDefault()
    {
        Assert.Equal(["name", "total", "created_at", "id"], Definition.AllowedFields);
        Assert.Contains("name, total, created_at, id", Definition.Description);
        Assert.Contains("Default: name", Definition.Description);
    }
}
