// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A ticket prefix a register used before changing it. No other register may take it: that would repeat ticket numbers already issued (CFG-04 RN-4).</summary>
public sealed class RetiredTicketPrefix : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private RetiredTicketPrefix()
    {
    }

    /// <summary>Gets the retired prefix (upper case, unique ignoring case).</summary>
    public string Prefix { get; private set; } = string.Empty;

    /// <summary>Gets the register that used the prefix and may take it back.</summary>
    public Guid RegisterId { get; private set; }

    /// <summary>Gets the instant the register stopped using the prefix.</summary>
    public DateTimeOffset RetiredAt { get; private set; }

    /// <summary>Records that a register stopped using a prefix.</summary>
    /// <param name="registerId">The register.</param>
    /// <param name="prefix">The prefix it stopped using.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>The retired prefix record.</returns>
    public static RetiredTicketPrefix Retire(Guid registerId, string prefix, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), RegisterId = registerId, Prefix = prefix.ToUpperInvariant(), RetiredAt = now };
}
