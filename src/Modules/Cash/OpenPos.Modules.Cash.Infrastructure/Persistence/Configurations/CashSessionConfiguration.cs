// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

internal sealed class CashSessionConfiguration : IEntityTypeConfiguration<CashSession>
{
    public void Configure(EntityTypeBuilder<CashSession> b)
    {
        b.ToTable("cash_sessions");
        b.HasKey(entity => entity.Id);
        b.Ignore(entity => entity.DomainEvents);
        b.Ignore(entity => entity.IsDeclared);
        b.Ignore(entity => entity.IsOpen);
        b.Ignore(entity => entity.IsReleased);
        b.Property(entity => entity.Status).HasUpperSnakeConversion(20);
        b.Property(entity => entity.OpeningFloat).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.OpeningBreakdown).HasColumnType("jsonb").HasConversion(new BreakdownConverter());
        b.Property(entity => entity.SuggestedFloat).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.OpeningNote).HasMaxLength(500);
        b.Property(entity => entity.ClosingTolerance).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.CountedCash).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.ClosingBreakdown).HasColumnType("jsonb").HasConversion(new BreakdownConverter());
        b.Property(entity => entity.FloatLeft).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.DeclaredMethodCounts).HasColumnType("jsonb").HasConversion(
            new MethodCountsConverter(),
            new ValueComparer<IReadOnlyList<MethodCount>>(
                (left, right) => left != null && right != null && left.SequenceEqual(right),
                item => item.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
                item => item.ToList()));
        b.Property(entity => entity.ExpectedCash).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.CashDifference).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.DifferenceBeforeLateSync).HasColumnType("numeric(19,4)");
        b.Property(entity => entity.ClosingCashMethodId);
        b.Property(entity => entity.ClosingNote).HasMaxLength(500);

        // CAJ-01 RN-1: at most one OPEN or CLOSING session per register.
        b.HasIndex(entity => entity.RegisterId).IsUnique().HasFilter("status IN ('OPEN', 'CLOSING')");
        b.HasIndex(entity => new { entity.RegisterId, entity.Number }).IsUnique();
        b.HasIndex(entity => entity.OpenedAt);
        b.HasIndex(entity => new { entity.OpenedBy, entity.OpenedAt });
    }
}
