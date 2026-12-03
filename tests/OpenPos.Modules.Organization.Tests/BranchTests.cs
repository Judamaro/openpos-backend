// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Tests;

public sealed class BranchTests
{
    private static Branch NewBranch() => Branch.Create("sur", "Sucursal Sur", null, null, null, null).Value;

    [Fact]
    public void Create_WithValidData_NormalizesTheCodeAndStartsActiveAndNotMain()
    {
        var result = Branch.Create(" sur-1 ", " Sucursal Sur ", "", " 3001234567 ", "America/Bogota", "EST-01");

        Assert.True(result.IsSuccess);
        Assert.Equal("SUR-1", result.Value.Code);
        Assert.Equal("Sucursal Sur", result.Value.Name);
        Assert.Null(result.Value.Address);
        Assert.Equal("3001234567", result.Value.Phone);
        Assert.Equal(BranchStatus.Active, result.Value.Status);
        Assert.False(result.Value.IsMain);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("ABCDEFGHIJK")]
    [InlineData("AB CD")]
    [InlineData("AB_C")]
    [InlineData("")]
    public void Create_WithMalformedCode_FailsOnTheCodeField(string code)
    {
        var result = Branch.Create(code, "Sur", null, null, null, null);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Contains(result.Error.Errors!, error => error.Field == "code");
    }

    [Fact]
    public void Create_WithBadNameTimezoneAndFiscalCode_ListsEveryField()
    {
        var result = Branch.Create("SUR", "", null, null, "Mars/Olympus", new string('9', 21));

        Assert.True(result.IsFailure);
        Assert.Equal(["fiscal_establishment_code", "name", "timezone"], result.Error.Errors!.Select(error => error.Field).Order().ToArray());
    }

    [Fact]
    public void Update_WithChangedFields_ReturnsOldAndNewValuesAndKeepsTheCode()
    {
        var branch = NewBranch();

        var result = branch.Update(new BranchPatch(Name: "Sur 2", Phone: "123", Timezone: "America/Bogota"));

        Assert.True(result.IsSuccess);
        Assert.Equal(["name", "phone", "timezone"], result.Value.Select(change => change.Field).ToArray());
        Assert.Equal("Sucursal Sur", result.Value.Single(change => change.Field == "name").Old);
        Assert.Equal("Sur 2", result.Value.Single(change => change.Field == "name").New);
        Assert.Equal("SUR", branch.Code);
    }

    [Fact]
    public void Update_WithTheSameValues_ReturnsNoChanges()
    {
        var branch = NewBranch();

        var result = branch.Update(new BranchPatch(Name: "Sucursal Sur"));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public void Update_WithEmptyString_ClearsAnOptionalText()
    {
        var branch = Branch.Create("SUR", "Sur", "Calle 1", null, null, null).Value;

        var result = branch.Update(new BranchPatch(Address: ""));

        Assert.True(result.IsSuccess);
        Assert.Null(branch.Address);
    }

    [Fact]
    public void Update_WithInvalidValue_FailsAndChangesNothing()
    {
        var branch = NewBranch();

        var result = branch.Update(new BranchPatch(Name: "Nuevo", Timezone: "nope"));

        Assert.True(result.IsFailure);
        Assert.Equal("Sucursal Sur", branch.Name);
    }

    [Fact]
    public void Deactivate_WhenMain_ReturnsBranchIsMain()
    {
        var main = Branch.CreateMain("MAIN", "Principal", null, null);

        var result = main.Deactivate(hasActiveRegisters: false);

        Assert.Equal(ErrorCodes.BranchIsMain, result.Error.Code);
        Assert.Equal(BranchStatus.Active, main.Status);
    }

    [Fact]
    public void Deactivate_WithActiveRegisters_ReturnsBranchHasActiveRegisters()
    {
        var branch = NewBranch();

        var result = branch.Deactivate(hasActiveRegisters: true);

        Assert.Equal(ErrorCodes.BranchHasActiveRegisters, result.Error.Code);
        Assert.Equal(BranchStatus.Active, branch.Status);
    }

    [Fact]
    public void Deactivate_WhenNotMainAndWithoutActiveRegisters_DeactivatesOnce()
    {
        var branch = NewBranch();

        Assert.True(branch.Deactivate(false).Value);
        Assert.False(branch.Deactivate(false).Value);
        Assert.Equal(BranchStatus.Inactive, branch.Status);
    }

    [Fact]
    public void Activate_WhenInactive_ActivatesWithoutConditions()
    {
        var branch = NewBranch();
        branch.Deactivate(false);

        Assert.True(branch.Activate());
        Assert.False(branch.Activate());
        Assert.Equal(BranchStatus.Active, branch.Status);
    }

    [Fact]
    public void MakeMain_WhenInactive_ReturnsBranchInactive()
    {
        var branch = NewBranch();
        branch.Deactivate(false);

        var result = branch.MakeMain();

        Assert.Equal(ErrorCodes.BranchInactive, result.Error.Code);
        Assert.False(branch.IsMain);
    }

    [Fact]
    public void MakeMain_WhenActive_PromotesOnlyOnce()
    {
        var branch = NewBranch();

        Assert.True(branch.MakeMain().Value);
        Assert.False(branch.MakeMain().Value);
        Assert.True(branch.IsMain);
    }
}
