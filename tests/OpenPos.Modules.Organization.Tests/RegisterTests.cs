// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Tests;

public sealed class RegisterTests
{
    private static Branch ActiveBranch() => Branch.Create("SUR", "Sur", null, null, null, null).Value;

    private static Register NewRegister(long next = 1) =>
        Register.CreateIn(ActiveBranch(), "caja-2", "Caja 2", "B-", next, null).Value;

    [Fact]
    public void CreateIn_WithValidData_NormalizesAndStartsActive()
    {
        var branch = ActiveBranch();

        var result = Register.CreateIn(branch, " caja-2 ", " Caja 2 ", "b-", 120, null);

        Assert.True(result.IsSuccess);
        Assert.Equal(branch.Id, result.Value.BranchId);
        Assert.Equal("CAJA-2", result.Value.Code);
        Assert.Equal("B-", result.Value.TicketPrefix);
        Assert.Equal(120, result.Value.NextTicketNumber);
        Assert.Equal(RegisterStatus.Active, result.Value.Status);
    }

    [Fact]
    public void CreateIn_WithoutPrefixOrNumber_DerivesThePrefixFromTheCodeAndStartsAtOne()
    {
        var result = Register.CreateIn(ActiveBranch(), "C2", "Caja 2", null, null, null);

        Assert.Equal("C2-", result.Value.TicketPrefix);
        Assert.Equal(1, result.Value.NextTicketNumber);
    }

    [Fact]
    public void CreateIn_WithAnInactiveBranch_ReturnsBranchInactive()
    {
        var branch = ActiveBranch();
        branch.Deactivate(false);

        var result = Register.CreateIn(branch, "C2", "Caja 2", null, null, null);

        Assert.Equal(ErrorCodes.BranchInactive, result.Error.Code);
    }

    [Fact]
    public void CreateIn_WithMalformedFields_ListsEveryField()
    {
        var result = Register.CreateIn(ActiveBranch(), "TOO-LONG-CODE", "", "a b", 0, null);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Equal(["code", "name", "next_ticket_number", "ticket_prefix"], result.Error.Errors!.Select(error => error.Field).Order().ToArray());
    }

    [Fact]
    public void CreateIn_WithAnEmptyPrefix_IsAllowed()
    {
        var result = Register.CreateIn(ActiveBranch(), "C2", "Caja 2", "", null, null);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.TicketPrefix);
    }

    [Fact]
    public void Update_LoweringTheNextTicketNumber_ReturnsTicketNumberDecrease()
    {
        var register = NewRegister(120);

        var result = register.Update(new RegisterPatch(NextTicketNumber: 100));

        Assert.Equal(ErrorCodes.TicketNumberDecrease, result.Error.Code);
        Assert.Equal(120, register.NextTicketNumber);
    }

    [Fact]
    public void Update_RaisingTheNextTicketNumber_ReportsTheOldAndNewValue()
    {
        var register = NewRegister(120);

        var result = register.Update(new RegisterPatch(NextTicketNumber: 500));

        Assert.True(result.IsSuccess);
        var change = Assert.Single(result.Value);
        Assert.Equal("next_ticket_number", change.Field);
        Assert.Equal(120L, change.Old);
        Assert.Equal(500L, change.New);
        Assert.Equal(500, register.NextTicketNumber);
    }

    [Fact]
    public void Update_WithTheSameNextTicketNumber_IsNotAChange()
    {
        var register = NewRegister(120);

        var result = register.Update(new RegisterPatch(NextTicketNumber: 120));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public void Update_WithNameAndPrefixAndPrinter_TracksEachChange()
    {
        var register = NewRegister();
        var printer = Guid.NewGuid();

        var result = register.Update(new RegisterPatch("Caja Dos", "dos-", null, printer));

        Assert.Equal(["name", "ticket_prefix", "default_printer_id"], result.Value.Select(change => change.Field).ToArray());
        Assert.Equal("DOS-", register.TicketPrefix);
        Assert.Equal(printer, register.DefaultPrinterId);
    }

    [Fact]
    public void Update_WithTheEmptyGuid_ClearsTheDefaultPrinter()
    {
        var register = Register.CreateIn(ActiveBranch(), "C2", "Caja 2", "B-", null, Guid.NewGuid()).Value;

        register.Update(new RegisterPatch(DefaultPrinterId: Guid.Empty));

        Assert.Null(register.DefaultPrinterId);
    }

    [Fact]
    public void Update_WithInvalidPrefix_FailsAndChangesNothing()
    {
        var register = NewRegister();

        var result = register.Update(new RegisterPatch(Name: "Otro", TicketPrefix: "no valido!"));

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Equal("Caja 2", register.Name);
    }

    [Fact]
    public void Deactivate_WithAnOpenSession_ReturnsRegisterHasOpenSession()
    {
        var register = NewRegister();

        var result = register.Deactivate(hasOpenSession: true);

        Assert.Equal(ErrorCodes.RegisterHasOpenSession, result.Error.Code);
        Assert.Equal(RegisterStatus.Active, register.Status);
    }

    [Fact]
    public void Deactivate_WithoutOpenSession_DeactivatesOnce()
    {
        var register = NewRegister();

        Assert.True(register.Deactivate(false).Value);
        Assert.False(register.Deactivate(false).Value);
        Assert.Equal(RegisterStatus.Inactive, register.Status);
    }

    [Fact]
    public void Activate_WithAnInactiveBranch_ReturnsBranchInactive()
    {
        var branch = ActiveBranch();
        var register = Register.CreateIn(branch, "C2", "Caja 2", "B-", null, null).Value;
        register.Deactivate(false);
        branch.Deactivate(false);

        var result = register.Activate(branch);

        Assert.Equal(ErrorCodes.BranchInactive, result.Error.Code);
        Assert.Equal(RegisterStatus.Inactive, register.Status);
    }

    [Fact]
    public void Activate_WithAnActiveBranch_ReactivatesOnce()
    {
        var branch = ActiveBranch();
        var register = Register.CreateIn(branch, "C2", "Caja 2", "B-", null, null).Value;
        register.Deactivate(false);

        Assert.True(register.Activate(branch).Value);
        Assert.False(register.Activate(branch).Value);
    }
}
