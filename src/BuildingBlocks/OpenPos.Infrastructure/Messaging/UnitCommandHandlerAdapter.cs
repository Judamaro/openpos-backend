// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Lets handlers of response-less commands run through the uniform <c>Result&lt;T&gt;</c> pipeline.</summary>
internal sealed class UnitCommandHandlerAdapter<TCommand>(ICommandHandler<TCommand> inner) : ICommandHandler<TCommand, Unit>
    where TCommand : ICommand
{
    public async Task<Result<Unit>> Handle(TCommand command, CancellationToken cancellationToken) =>
        (await inner.Handle(command, cancellationToken)).ToUnitResult();
}
