// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.SharedKernel.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.SharedKernel.Results;

namespace OpenPos.IntegrationTests.Probe;

public sealed class CommandCounter
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public int Increment() => Interlocked.Increment(ref _count);

    public void Reset() => Interlocked.Exchange(ref _count, 0);
}

public sealed class EventCollector
{
    private readonly List<string> _handled = [];

    public IReadOnlyList<string> Handled
    {
        get
        {
            lock (_handled)
            {
                return _handled.ToList();
            }
        }
    }

    public int ExplodeCalls { get; set; }

    public void Add(string message)
    {
        lock (_handled)
        {
            _handled.Add(message);
        }
    }

    public void Reset()
    {
        lock (_handled)
        {
            _handled.Clear();
        }

        ExplodeCalls = 0;
    }
}

public sealed record CountingResponse(string Name, int Executions);

public sealed record CountingCommand(string Name, string? IdempotencyKey) : ICommand<CountingResponse>, IIdempotentCommand;

public sealed class CountingCommandHandler(CommandCounter counter) : ICommandHandler<CountingCommand, CountingResponse>
{
    public Task<Result<CountingResponse>> Handle(CountingCommand command, CancellationToken cancellationToken) =>
        Task.FromResult<Result<CountingResponse>>(new CountingResponse(command.Name, counter.Increment()));
}

/// <summary>Always fails after counting: proves that failed commands are neither committed nor remembered by the idempotency store.</summary>
public sealed record FailingIdempotentCommand(string? IdempotencyKey) : ICommand<CountingResponse>, IIdempotentCommand;

public sealed class FailingIdempotentCommandHandler(CommandCounter counter) : ICommandHandler<FailingIdempotentCommand, CountingResponse>
{
    public Task<Result<CountingResponse>> Handle(FailingIdempotentCommand command, CancellationToken cancellationToken)
    {
        counter.Increment();
        return Task.FromResult<Result<CountingResponse>>(Error.From(OpenPos.SharedKernel.ErrorCodes.InsufficientStock));
    }
}

public sealed record NoteCommand(string Note) : ICommand;

public sealed class NoteCommandHandler(CommandCounter counter) : ICommandHandler<NoteCommand>
{
    public Task<Result> Handle(NoteCommand command, CancellationToken cancellationToken)
    {
        counter.Increment();
        return Task.FromResult(Result.Success());
    }
}

public sealed record ValidatedCommand(string Name, int Quantity) : ICommand;

public sealed class ValidatedCommandValidator : AbstractValidator<ValidatedCommand>
{
    public ValidatedCommandValidator()
    {
        RuleFor(c => c.Name).NotEmpty();
        RuleFor(c => c.Quantity).GreaterThan(0);
    }
}

public sealed class ValidatedCommandHandler(CommandCounter counter) : ICommandHandler<ValidatedCommand>
{
    public Task<Result> Handle(ValidatedCommand command, CancellationToken cancellationToken)
    {
        counter.Increment();
        return Task.FromResult(Result.Success());
    }
}

[IntegrationEventType("test.happened")]
public sealed record TestHappened(string Message) : IIntegrationEvent;

[IntegrationEventType("test.exploded")]
public sealed record TestExploded(string Message) : IIntegrationEvent;

public sealed class TestHappenedHandler(EventCollector collector) : IIntegrationEventHandler<TestHappened>
{
    public Task HandleAsync(IntegrationEventEnvelope<TestHappened> envelope, CancellationToken cancellationToken)
    {
        collector.Add(envelope.Payload.Message);
        return Task.CompletedTask;
    }
}

public sealed class TestExplodedHandler(EventCollector collector) : IIntegrationEventHandler<TestExploded>
{
    public Task HandleAsync(IntegrationEventEnvelope<TestExploded> envelope, CancellationToken cancellationToken)
    {
        collector.ExplodeCalls++;
        throw new InvalidOperationException("boom from handler");
    }
}

/// <summary>Publishes an integration event and an audit entry, then optionally fails: everything must roll back together.</summary>
public sealed record PublishAndAuditCommand(string Message, bool Fail) : ICommand;

public sealed class PublishAndAuditCommandHandler(IEventBus bus, IAuditLog audit) : ICommandHandler<PublishAndAuditCommand>
{
    public async Task<Result> Handle(PublishAndAuditCommand command, CancellationToken cancellationToken)
    {
        await bus.PublishAsync(new TestHappened(command.Message), cancellationToken: cancellationToken);
        await audit.RecordAsync(new AuditEntry("probe.command.executed", "probe", command.Message), cancellationToken);
        return command.Fail ? Error.From(OpenPos.SharedKernel.ErrorCodes.InsufficientStock) : Result.Success();
    }
}

/// <summary>Publishes and then throws, to prove exceptions roll the transaction back too.</summary>
public sealed record PublishThenThrowCommand(string Message) : ICommand;

public sealed class PublishThenThrowCommandHandler(IEventBus bus) : ICommandHandler<PublishThenThrowCommand>
{
    public async Task<Result> Handle(PublishThenThrowCommand command, CancellationToken cancellationToken)
    {
        await bus.PublishAsync(new TestHappened(command.Message), cancellationToken: cancellationToken);
        throw new InvalidOperationException("handler crashed");
    }
}

/// <summary>Query: the dispatcher also runs queries through the pipeline (without a transaction).</summary>
public sealed record EchoQuery(string Value) : IQuery<string>;

public sealed class EchoQueryHandler : IQueryHandler<EchoQuery, string>
{
    public Task<Result<string>> Handle(EchoQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(query.Value);
}
