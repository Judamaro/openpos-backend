// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Scoped collaborators of a <see cref="ModuleDbContext"/>. Absent (null) at design time and in the migrator.</summary>
/// <param name="session">Shared connection and transaction of the current scope.</param>
/// <param name="clock">Source of the timestamps stamped on audited entities.</param>
/// <param name="actor">The acting user, recorded as creator of new entities.</param>
public sealed class ModuleDbContextServices(IDbSession session, IClock clock, ICurrentActor actor)
{
    /// <summary>Gets the shared connection and transaction of the current scope.</summary>
    public IDbSession Session { get; } = session;

    /// <summary>Gets the clock that supplies audit timestamps.</summary>
    public IClock Clock { get; } = clock;

    /// <summary>Gets the actor that is stamped as creator of new entities.</summary>
    public ICurrentActor Actor { get; } = actor;
}
