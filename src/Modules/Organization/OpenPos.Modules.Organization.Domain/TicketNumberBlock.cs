// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A range of consecutive ticket numbers of a register reserved for one terminal so it can sell offline (OFF-01 RN-3, ADR 0017 section 3).</summary>
public sealed class TicketNumberBlock : AggregateRoot<Guid>
{
    /// <summary>The most blocks a terminal can hold at once without having used them up (the current one and the next).</summary>
    public const int MaxOpenPerTerminal = 2;

    /// <summary>Required by Entity Framework Core.</summary>
    private TicketNumberBlock()
    {
    }

    /// <summary>Gets the register whose counter the block was taken from.</summary>
    public Guid RegisterId { get; private set; }

    /// <summary>Gets the terminal the block was issued to.</summary>
    public Guid TerminalId { get; private set; }

    /// <summary>Gets the ticket prefix of the register when the block was issued.</summary>
    public string Prefix { get; private set; } = string.Empty;

    /// <summary>Gets the first number of the block.</summary>
    public long RangeFrom { get; private set; }

    /// <summary>Gets the last number of the block.</summary>
    public long RangeTo { get; private set; }

    /// <summary>Gets the instant the block was issued.</summary>
    public DateTimeOffset IssuedAt { get; private set; }

    /// <summary>Gets the instant the terminal used up the block, if it did.</summary>
    public DateTimeOffset? ExhaustedAt { get; private set; }

    /// <summary>Gets the instant the block was closed because the terminal was revoked or the register deactivated, if it was.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Gets the numbers of the block that offline sales already used (OFF-02 RN-8).</summary>
    public long[] UsedNumbers { get; private set; } = [];

    /// <summary>Parses the ticket number a terminal printed from this block: the prefix of the block followed by the zero-padded number.</summary>
    /// <param name="ticketNumber">The ticket number as the terminal sent it.</param>
    /// <param name="number">The numeric part when it is one number of the block's range in its canonical format.</param>
    /// <returns>True when <paramref name="ticketNumber"/> is <c>prefix + padded number</c> and the number is inside the range.</returns>
    public bool TryParse(string ticketNumber, out long number)
    {
        number = 0;
        if (!ticketNumber.StartsWith(Prefix, StringComparison.Ordinal)
            || !long.TryParse(ticketNumber.AsSpan(Prefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            || parsed < RangeFrom
            || parsed > RangeTo
            || TicketNumbering.Format(Prefix, parsed) != ticketNumber)
        {
            return false;
        }

        number = parsed;
        return true;
    }

    /// <summary>Marks a number of the block as used by an offline sale; the block is exhausted once its last number is used.</summary>
    /// <param name="number">The number inside the range.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>False when the number was already used.</returns>
    public bool Use(long number, DateTimeOffset now)
    {
        if (UsedNumbers.Contains(number))
        {
            return false;
        }

        UsedNumbers = [.. UsedNumbers, number];
        if (number == RangeTo)
        {
            ExhaustedAt ??= now;
        }

        return true;
    }

    /// <summary>Issues a block.</summary>
    /// <param name="registerId">The register.</param>
    /// <param name="terminalId">The terminal.</param>
    /// <param name="prefix">The ticket prefix of the register.</param>
    /// <param name="rangeFrom">The first number.</param>
    /// <param name="size">How many numbers the block has.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The new block.</returns>
    public static TicketNumberBlock Issue(Guid registerId, Guid terminalId, string prefix, long rangeFrom, int size, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            RegisterId = registerId,
            TerminalId = terminalId,
            Prefix = prefix,
            RangeFrom = rangeFrom,
            RangeTo = rangeFrom + size - 1,
            IssuedAt = now,
        };
}
