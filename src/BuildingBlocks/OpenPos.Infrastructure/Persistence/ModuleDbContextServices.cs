// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Scoped collaborators of a <see cref="ModuleDbContext"/>. Absent (null) at design time and in the migrator.</summary>
public sealed class ModuleDbContextServices(IDbSession session, IClock clock, ICurrentActor actor)
{
    public IDbSession Session { get; } = session;

    public IClock Clock { get; } = clock;

    public ICurrentActor Actor { get; } = actor;
}
