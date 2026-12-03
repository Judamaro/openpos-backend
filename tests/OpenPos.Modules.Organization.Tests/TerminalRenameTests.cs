// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Tests;

public sealed class TerminalRenameTests
{
    private static Terminal NewTerminal() => Terminal.Pair(Guid.NewGuid(), "Tablet", "android", "hash", DateTimeOffset.UtcNow);

    [Fact]
    public void Rename_WithANewName_TrimsAndChangesIt()
    {
        var terminal = NewTerminal();

        var result = terminal.Rename("  Tablet barra ");

        Assert.True(result.Value);
        Assert.Equal("Tablet barra", terminal.Name);
    }

    [Fact]
    public void Rename_WithTheSameName_IsNotAChange()
    {
        var terminal = NewTerminal();

        Assert.False(terminal.Rename("Tablet").Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Rename_WithABlankName_FailsValidation(string? name)
    {
        var terminal = NewTerminal();

        var result = terminal.Rename(name);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Equal("Tablet", terminal.Name);
    }

    [Fact]
    public void Rename_WithMoreThan60Characters_FailsValidation()
    {
        var result = NewTerminal().Rename(new string('x', 61));

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
    }
}
