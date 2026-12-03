// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A rate inside a profile, applied in <see cref="Sequence"/> order (compound rates build on the previous ones).</summary>
public sealed class TaxProfileRate : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private TaxProfileRate()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="TaxProfileRate" /> class.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="rateId">The rate.</param>
    /// <param name="sequence">The position in the application order, starting at 1.</param>
    public TaxProfileRate(Guid profileId, Guid rateId, int sequence)
    {
        ProfileId = profileId;
        RateId = rateId;
        Sequence = sequence;
    }

    /// <summary>Gets the profile.</summary>
    public Guid ProfileId { get; private set; }

    /// <summary>Gets the rate.</summary>
    public Guid RateId { get; private set; }

    /// <summary>Gets the position in the application order, starting at 1.</summary>
    public int Sequence { get; internal set; }
}
