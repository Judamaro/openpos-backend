// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Lets handlers of response-less commands run through the uniform <c>Result&lt;T&gt;</c> pipeline.</summary>
/// <typeparam name="TCommand">The response-less command type.</typeparam>
/// <param name="inner">The wrapped handler.</param>
internal sealed class UnitCommandHandlerAdapter<TCommand>(ICommandHandler<TCommand> inner) : ICommandHandler<TCommand, Unit>
    where TCommand : ICommand
{
    /// <inheritdoc />
    public async Task<Result<Unit>> Handle(TCommand command, CancellationToken cancellationToken) =>
        (await inner.Handle(command, cancellationToken)).ToUnitResult();
}
