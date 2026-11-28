// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Tests;

public sealed class StructureTests
{
    [Theory]
    [InlineData("A-", 1, "A-00000001")]
    [InlineData("C2-", 42, "C2-00000042")]
    [InlineData("", 123456789, "123456789")]
    [InlineData("T", 99999999, "T99999999")]
    public void Format_WithPrefixAndNumber_ReturnsPrefixPlusZeroPaddedCounter(string prefix, long number, string expected) =>
        Assert.Equal(expected, TicketNumbering.Format(prefix, number));

    [Fact]
    public void Create_WithRegisterData_StartsTheCounterAtOne()
    {
        var register = Register.Create(Guid.NewGuid(), "caja-1", "Caja 1", " A- ");

        Assert.Equal(1, register.NextTicketNumber);
        Assert.Equal("A-", register.TicketPrefix);
        Assert.Equal("CAJA-1", register.Code);
        Assert.Equal(RegisterStatus.Active, register.Status);
    }

    [Fact]
    public void Revoke_WhenCalledTwice_IsIdempotentAndBlocksHeartbeats()
    {
        var now = DateTimeOffset.UtcNow;
        var terminal = Terminal.Pair(Guid.NewGuid(), " Tablet ", "", "hash", now);

        Assert.Equal("Tablet", terminal.Name);
        Assert.Equal("unknown", terminal.Platform);
        Assert.True(terminal.Heartbeat(now.AddMinutes(1), "2.0").IsSuccess);
        Assert.Equal(now.AddMinutes(1), terminal.LastSeenAt);
        Assert.Equal("2.0", terminal.AppVersion);

        Assert.True(terminal.Revoke(now.AddMinutes(2)));
        Assert.False(terminal.Revoke(now.AddMinutes(3)));
        Assert.Equal(now.AddMinutes(2), terminal.RevokedAt);
        Assert.False(terminal.IsActive);
        Assert.Equal(ErrorCodes.Unauthenticated, terminal.Heartbeat(now.AddMinutes(4), null).Error.Code);
    }

    [Fact]
    public void Issue_WithNow_ExpiresAfterTenMinutes()
    {
        var now = DateTimeOffset.UtcNow;

        var code = TerminalPairingCode.Issue("hash", Guid.NewGuid(), now, null);

        Assert.Equal(now.AddMinutes(10), code.ExpiresAt);
        Assert.Null(code.UsedAt);
    }
}
