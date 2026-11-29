// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>A completed backup that the retention policy may keep or prune.</summary>
/// <param name="Id">The backup.</param>
/// <param name="FinishedAt">When it finished.</param>
public sealed record RetentionCandidate(Guid Id, DateTimeOffset FinishedAt);
