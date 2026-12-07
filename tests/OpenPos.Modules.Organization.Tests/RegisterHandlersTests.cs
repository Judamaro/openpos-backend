// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Tests;

public sealed class RegisterHandlersTests
{
    private readonly IRegisterRepository _registers = Substitute.For<IRegisterRepository>();
    private readonly IBranchRepository _branches = Substitute.For<IBranchRepository>();
    private readonly ITerminalRepository _terminals = Substitute.For<ITerminalRepository>();
    private readonly ICashSessionProbe _probe = Substitute.For<ICashSessionProbe>();
    private readonly IOrganizationUnitOfWork _unitOfWork = Substitute.For<IOrganizationUnitOfWork>();
    private readonly IAuditLog _audit = Substitute.For<IAuditLog>();
    private readonly IEventBus _events = Substitute.For<IEventBus>();
    private readonly ISessionRevocation _sessions = Substitute.For<ISessionRevocation>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly RegisterHandlers _handlers;
    private readonly Branch _branch = Branch.Create("SUR", "Sur", null, null, null, null).Value;
    private readonly Register _register;

    public RegisterHandlersTests()
    {
        _clock.UtcNow.Returns(DateTimeOffset.UtcNow);
        _register = Register.CreateIn(_branch, "C2", "Caja 2", "B-", 120, null).Value;
        _registers.GetAsync(_register.Id, Arg.Any<CancellationToken>()).Returns(_register);
        _branches.GetAsync(_branch.Id, Arg.Any<CancellationToken>()).Returns(_branch);
        var revoker = new TerminalRevoker(_unitOfWork, Substitute.For<ITicketBlockRepository>(), _sessions, _clock, _audit, _events);
        _handlers = new RegisterHandlers(_registers, _branches, _terminals, revoker, _probe, _unitOfWork, _clock, _audit, _events);
    }

    [Fact]
    public async Task Deactivate_WithAnOpenSession_ReturnsConflictAndTouchesNothing()
    {
        _probe.HasActiveSessionAsync(_register.Id, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _handlers.Handle(new DeactivateRegisterCommand(_register.Id, _register.Version), CancellationToken.None);

        Assert.Equal(ErrorCodes.RegisterHasOpenSession, result.Error.Code);
        Assert.Equal(RegisterStatus.Active, _register.Status);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _events.DidNotReceiveWithAnyArgs().PublishAsync<RegisterDeactivated>(default!, default, default);
    }

    [Fact]
    public async Task Deactivate_WithPairedTerminals_RevokesThemAndPublishesTheEvents()
    {
        var terminal = Terminal.Pair(_register.Id, "Tablet", "android", "hash", DateTimeOffset.UtcNow);
        var other = Terminal.Pair(_register.Id, "Movil", "ios", "hash2", DateTimeOffset.UtcNow);
        _terminals.ListActiveOfRegisterAsync(_register.Id, Arg.Any<CancellationToken>()).Returns([terminal, other]);
        _sessions.RevokeTerminalSessionsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(1);

        var result = await _handlers.Handle(new DeactivateRegisterCommand(_register.Id, _register.Version), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(RegisterStatus.Inactive, _register.Status);
        Assert.Equal(TerminalStatus.Revoked, terminal.Status);
        Assert.Equal(TerminalStatus.Revoked, other.Status);
        await _events.Received(2).PublishAsync(Arg.Any<TerminalRevoked>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await _events.Received(1).PublishAsync(Arg.Is<RegisterDeactivated>(published => published.TerminalsRevoked == 2), _branch.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_WithALowerTicketNumber_ReturnsTicketNumberDecrease()
    {
        var result = await _handlers.Handle(new UpdateRegisterCommand(_register.Id, _register.Version, new RegisterPatch(NextTicketNumber: 100)), CancellationToken.None);

        Assert.Equal(ErrorCodes.TicketNumberDecrease, result.Error.Code);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_WithATakenPrefix_ReturnsTicketPrefixTaken()
    {
        _registers.TicketPrefixExistsAsync("C-", _register.Id, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _handlers.Handle(new UpdateRegisterCommand(_register.Id, _register.Version, new RegisterPatch(TicketPrefix: "c-")), CancellationToken.None);

        Assert.Equal(ErrorCodes.TicketPrefixTaken, result.Error.Code);
    }

    [Fact]
    public async Task Update_RaisingTheTicketNumber_AuditsTheOldAndNewValue()
    {
        var result = await _handlers.Handle(new UpdateRegisterCommand(_register.Id, _register.Version, new RegisterPatch(NextTicketNumber: 500)), CancellationToken.None);

        Assert.True(result.IsSuccess);
        await _audit.Received(1).RecordAsync(
            Arg.Is<AuditEntry>(entry => entry.Action == "register.updated"
                && ((Dictionary<string, object?>)entry.Before!)["next_ticket_number"]!.Equals(120L)
                && ((Dictionary<string, object?>)entry.After!)["next_ticket_number"]!.Equals(500L)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_WithAStaleVersion_ReturnsVersionMismatch()
    {
        var result = await _handlers.Handle(new UpdateRegisterCommand(_register.Id, 99, new RegisterPatch(Name: "Otro")), CancellationToken.None);

        Assert.Equal(ErrorCodes.VersionMismatch, result.Error.Code);
    }

    [Fact]
    public async Task Create_WithATakenCode_ReturnsRegisterCodeTaken()
    {
        _registers.CodeExistsAsync(_branch.Id, "C3", Arg.Any<CancellationToken>()).Returns(true);

        var result = await _handlers.Handle(new CreateRegisterCommand(_branch.Id, "c3", "Caja 3", null, null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.RegisterCodeTaken, result.Error.Code);
    }

    [Fact]
    public async Task Update_ChangingThePrefix_RetiresTheOldOneAndLocksNothing()
    {
        var result = await _handlers.Handle(new UpdateRegisterCommand(_register.Id, _register.Version, new RegisterPatch(TicketPrefix: "c-")), CancellationToken.None);

        Assert.True(result.IsSuccess);
        await _registers.Received(1).RetirePrefixAsync(_register.Id, "B-", "C-", Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_WithoutChangingThePrefix_RetiresNothing()
    {
        await _handlers.Handle(new UpdateRegisterCommand(_register.Id, _register.Version, new RegisterPatch(Name: "Otra")), CancellationToken.None);

        await _registers.DidNotReceiveWithAnyArgs().RetirePrefixAsync(default, default!, default!, default, default);
    }

    [Fact]
    public async Task Update_TakingAPrefixRetiredByAnotherRegister_ReturnsTicketPrefixTaken()
    {
        // The repository reports live and retired prefixes of other registers alike.
        _registers.TicketPrefixExistsAsync("OLD-", _register.Id, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _handlers.Handle(new UpdateRegisterCommand(_register.Id, _register.Version, new RegisterPatch(TicketPrefix: "OLD-")), CancellationToken.None);

        Assert.Equal(ErrorCodes.TicketPrefixTaken, result.Error.Code);
        await _registers.DidNotReceiveWithAnyArgs().RetirePrefixAsync(default, default!, default!, default, default);
    }

    [Fact]
    public async Task Deactivate_LocksTheRegisterRowBeforeProbingTheSessions()
    {
        await _handlers.Handle(new DeactivateRegisterCommand(_register.Id, _register.Version), CancellationToken.None);

        Received.InOrder(() =>
        {
            _registers.LockAsync(_register.Id, Arg.Any<CancellationToken>());
            _probe.HasActiveSessionAsync(_register.Id, Arg.Any<CancellationToken>());
        });
    }
}
