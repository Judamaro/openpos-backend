// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>The file of an audit archive, ready to stream. The caller disposes the stream.</summary>
/// <param name="Content">The asset with its stream.</param>
/// <param name="FileName">The download name.</param>
public sealed record AuditArchiveFile(AssetContent Content, string FileName);
