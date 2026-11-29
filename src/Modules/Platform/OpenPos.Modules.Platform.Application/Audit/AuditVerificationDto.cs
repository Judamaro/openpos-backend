// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>The answer of <c>GET /audit/verify</c> (SEG-01 RN-4): always HTTP 200, even when the chain is broken.</summary>
/// <param name="Valid">Whether the whole range is intact.</param>
/// <param name="FirstBrokenId">The first entry whose hash does not match, if any.</param>
/// <param name="FirstBrokenSeq">The chain position of that entry, if any.</param>
/// <param name="Checked">How many entries were walked.</param>
public sealed record AuditVerificationDto(bool Valid, Guid? FirstBrokenId, long? FirstBrokenSeq, long Checked)
{
    /// <summary>Maps the verifier result.</summary>
    /// <param name="result">The result of the walk.</param>
    /// <returns>The DTO.</returns>
    public static AuditVerificationDto From(AuditChainVerification result) =>
        new(result.Valid, result.FirstBrokenId, result.FirstBrokenSeq, result.EntriesChecked);
}
